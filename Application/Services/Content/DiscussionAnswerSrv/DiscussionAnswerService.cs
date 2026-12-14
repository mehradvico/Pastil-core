using Application.Common.Dto.Result;
using Application.Common.Helpers;
using Application.Common.Service;
using Application.Services.CommonSrv.PushNotificationSrv.Iface;
using Application.Services.Content.DiscussionAnswerSrv.Dto;
using Application.Services.Content.DiscussionAnswerSrv.Iface;
using Application.Services.Content.DiscussionQuestionSrv.Dto;
using Application.Services.Content.DiscussionQuestionSrv.Iface;
using AutoMapper;
using Entities.Entities;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Content.DiscussionAnswerSrv
{
    public class DiscussionAnswerService : CommonSrv<DiscussionAnswer, DiscussionAnswerDto>, IDiscussionAnswerService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly IDiscussionQuestionService _topicService;
        private readonly IPushNotificationService _pushNotifications;
        private const string AnsweredPushLabel = "PushDiscussionQuestionAnswered";

        public DiscussionAnswerService(IDataBaseContext _context, IMapper mapper, IDiscussionQuestionService topicService, IPushNotificationService pushNotifications) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._topicService = topicService;
            this._pushNotifications = pushNotifications;
        }
        public async Task<BaseResultDto<DiscussionAnswerVDto>> FindAsyncVDto(long id)
        {
            var item = await _context.DiscussionAnswers.Include(s => s.User).Include(s => s.DiscussionQuestion).FirstOrDefaultAsync(s => s.Id == id && s.Deleted != true);
            if (item != null)
            {
                return new BaseResultDto<DiscussionAnswerVDto>(true, mapper.Map<DiscussionAnswerVDto>(item));
            }
            return new BaseResultDto<DiscussionAnswerVDto>(false, mapper.Map<DiscussionAnswerVDto>(item));
        }
        public DiscussionAnswerSearchDto Search(DiscussionAnswerInputDto searchDto)
        {
            var query = _context.DiscussionAnswers.Include(s => s.User).Include(s => s.Store).Where(s => !s.Deleted).IgnoreQueryFilters().AsQueryable();

            if (searchDto.Available.HasValue)
            {
                query = searchDto.Available.Value
                    ? query.Where(s => s.Active && s.AdminConfirm == true)
                    : query.Where(s => !s.Active);
            }

            if (searchDto.DiscussionQuestionId.HasValue)
            {
                query = query.Where(s => s.DiscussionQuestionId == searchDto.DiscussionQuestionId.Value);
            }

            if (searchDto.UserId.HasValue)
            {
                query = query.Include(s => s.DiscussionAnswerLikes.Where(a => a.UserId == searchDto.UserId.Value)).Where(s => s.UserId == searchDto.UserId.Value);
            }

            switch (searchDto.SortBy)
            {
                case Common.Enumerable.SortEnum.Old:
                    query = query.OrderBy(s => s.Id);
                    break;

                case Common.Enumerable.SortEnum.New:
                default:
                    query = query.OrderByDescending(s => s.Id);
                    break;
            }

            return new DiscussionAnswerSearchDto(searchDto, query, mapper);
        }
        public override async Task<BaseResultDto<DiscussionAnswerDto>> InsertAsyncDto(DiscussionAnswerDto dto)
        {
            try
            {
                var modelCheker = ModelHelper<DiscussionAnswerDto>.ModelErrors(dto);
                if (!modelCheker.IsSuccess)
                {
                    return modelCheker;
                }
                else
                {
                    var item = mapper.Map<DiscussionAnswer>(dto);
                    item.CreateDate = DateTime.Now;
                    item.Active = false;
                    await _context.DiscussionAnswers.AddAsync(item);
                    await _context.SaveChangesAsync();
                    return new BaseResultDto<DiscussionAnswerDto>(true, mapper.Map<DiscussionAnswerDto>(item));
                }

            }
            catch (Exception ex)
            {
                return new BaseResultDto<DiscussionAnswerDto>(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex), data: dto);
            }
        }

        public async Task<BaseResultDto> DiscussionAnswerActivationAsync(DiscussionAnswerActiveDto dto)
        {
            try
            {
                var questionId = await _context.DiscussionAnswers.AsNoTracking()
                    .Where(answer => answer.Id == dto.Id && !answer.Deleted)
                    .Select(answer => (long?)answer.DiscussionQuestionId)
                    .FirstOrDefaultAsync();
                if (!questionId.HasValue)
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.NothingFound);

                await using var transaction = await _context.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await _context.AcquireTransactionLockAsync($"discussion-moderation:{questionId.Value}");
                var item = await _context.DiscussionAnswers.AsTracking()
                    .Include(answer => answer.DiscussionQuestion).ThenInclude(question => question.Product)
                    .FirstOrDefaultAsync(answer => answer.Id == dto.Id && !answer.Deleted);

                if (item == null)
                {
                    return new BaseResultDto(isSuccess: false, val: Resource.Notification.NothingFound);
                }

                var becameVisible = dto.Active && (!item.Active || item.AdminConfirm != true);
                item.Active = dto.Active;
                item.AdminConfirm = dto.Active;
                await _context.SaveChangesAsync();

                var updateCountResult = _topicService.UpdateAnswerCountDto(new DiscussionQuestionDto
                {
                    Id = item.DiscussionQuestionId
                });

                if (!updateCountResult.IsSuccess)
                    return updateCountResult;

                if (becameVisible)
                    await QueueAnswerNotificationAsync(item);

                await transaction.CommitAsync();
                return new BaseResultDto(isSuccess: true);
            }
            catch (Exception ex)
            {
                return new BaseResultDto(isSuccess: false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(ex));
            }
        }

        private async Task QueueAnswerNotificationAsync(DiscussionAnswer answer)
        {
            var question = answer.DiscussionQuestion;
            var product = question?.Product;
            if (question is not { Active: true, AdminConfirm: true, Deleted: false } ||
                question.UserId == answer.UserId ||
                product is not { Active: true, Deleted: false })
                return;

            var answerId = answer.Id.ToString(CultureInfo.InvariantCulture);
            var alreadyQueued = await _context.PushNotifications.AsNoTracking().AnyAsync(push =>
                push.UserId == question.UserId && push.Token1 == answerId &&
                push.PushPattern.PushType.Label == AnsweredPushLabel);
            if (alreadyQueued)
                return;

            await _pushNotifications.SendPushAsync(AnsweredPushLabel, question.UserId,
                token1: answerId,
                token2: string.IsNullOrWhiteSpace(product.Name) ? "محصول" : product.Name.Trim(),
                token3: product.Id.ToString(CultureInfo.InvariantCulture),
                sendDate: DateTime.Now);
        }
    }
}
