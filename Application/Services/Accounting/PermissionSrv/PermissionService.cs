using Application.Common.Dto.Result;
using Application.Common.Enumerable;
using Application.Common.Interface;
using Application.Common.Security;
using Application.Common.Service;
using Application.Services.Accounting.PermissionSrv.Dto;
using Application.Services.Accounting.PermissionSrv.Iface;
using Application.Services.Dto;
using AutoMapper;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System;

namespace Application.Services.PermissionSrv
{
    public class PermissionService : CommonSrv<Permission, PermissionDto>, IPermissionService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;
        private readonly CurrentUserDto _currentUser;
        public PermissionService(IDataBaseContext _context, IMapper mapper, ICurrentUserHelper currentUserHelper) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
            this._currentUser = currentUserHelper.CurrentUser;
        }
        private IQueryable<Permission> BaseSaerch(PermissionInputDto searchDto)
        {
            var query = _context.Permissions.Include(s => s.Children).ThenInclude(s => s.Children).ThenInclude(s => s.Children).AsQueryable();
            query = query.Where(s => s.ParentId == searchDto.ParentId);
            if (searchDto.RoleId.HasValue)
            {
                query = query.Where(s => s.Roles.Any(s => s.Id.Equals(searchDto.RoleId)));
            }
            if (!string.IsNullOrEmpty(searchDto.Q))
            {
                query = query.Where(s => s.Name.Contains(searchDto.Q));
            }
            switch (searchDto.SortBy)
            {
                case Common.Enumerable.SortEnum.New:
                    {
                        query = query.OrderBy(s => s.Priority);
                        break;
                    }
                default:
                    break;
            }
            return query;
        }
        public PermissionSearchDto Search(PermissionInputDto searchDto)
        {
            var query = BaseSaerch(searchDto);
            return new PermissionSearchDto(searchDto, query, mapper);
        }

        public override BaseResultDto UpdateDto(PermissionDto dto)
        {
            var registered = dto == null ? null : _context.Permissions.AsNoTracking()
                .FirstOrDefault(p => p.Id == dto.Id && p.Area == "Admin" && p.Action != null);
            if (registered != null && (!string.Equals(dto.Area, registered.Area, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(dto.Controller, registered.Controller, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(dto.Action, registered.Action, StringComparison.OrdinalIgnoreCase)))
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            return base.UpdateDto(dto);
        }

        public override BaseResultDto DeleteDto(long id)
        {
            if (_context.Permissions.Any(p => p.Id == id && p.Area == "Admin" && p.Action != null))
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            return base.DeleteDto(id);
        }

        public BaseResultDto Menu()
        {
            var isAdmin = _currentUser.IsSuperAdmin;
            var roleId = _currentUser.RoleId;

            var all = _context.Permissions
                .Where(s => !s.Deleted && (s.Area == null || s.Area != TarantulaDirectLogin.Area))
                .Select(s => new MenuNode
                {
                    Id = s.Id,
                    Name = s.Name,
                    Label = s.Label,
                    Area = s.Area,
                    Controller = s.Controller,
                    Action = s.Action,
                    IsMenu = s.IsMenu,
                    Priority = s.Priority,
                    ParentId = s.ParentId,
                    Granted = s.Roles.Any(a => a.Id == roleId)
                })
                .ToList();

            if (!isAdmin)
            {
                foreach (var node in all.Where(n => SuperAdminControllers.Contains(n.Controller)))
                    node.Granted = false;
            }

            var children = all
                .Where(s => s.ParentId.HasValue)
                .GroupBy(s => s.ParentId.Value)
                .ToDictionary(g => g.Key, g => g.OrderBy(s => s.Priority).ThenBy(s => s.Id).ToList());

            List<MenuNode> ChildrenOf(long id) => children.GetValueOrDefault(id) ?? new List<MenuNode>();

            PermissionMenuDto ToDto(MenuNode node, bool withChildren) => new PermissionMenuDto
            {
                // Existing permission rows can retain the old title until the next sync.
                Name = withChildren &&
                    string.Equals(node.Area, "Admin", System.StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(node.Controller, "Delivery", System.StringComparison.OrdinalIgnoreCase)
                    ? "نحوه ارسال"
                    : node.Name,
                Label = node.Label,
                Area = node.Area,
                Controller = node.Controller,
                Action = node.Action,
                IsMenu = node.IsMenu,
                Priority = node.Priority,
                ParentId = node.ParentId,
                Children = withChildren
                    ? ChildrenOf(node.Id)
                        .Where(c => c.IsMenu && c.Granted && string.Equals(c.Controller, node.Controller, System.StringComparison.OrdinalIgnoreCase))
                        .Select(c => ToDto(c, false))
                        .ToList()
                    : new List<PermissionMenuDto>()
            };

            void CollectMenuItems(MenuNode parent, List<PermissionMenuDto> target)
            {
                foreach (var child in ChildrenOf(parent.Id))
                {
                    var isOwnAction = parent.ParentId.HasValue &&
                        string.Equals(child.Controller, parent.Controller, System.StringComparison.OrdinalIgnoreCase);

                    if (child.IsMenu && child.Granted && !isOwnAction)
                        target.Add(ToDto(child, true));

                    CollectMenuItems(child, target);
                }
            }

            var menu = new List<PermissionMenuDto>();
            foreach (var group in all.Where(s => !s.ParentId.HasValue).OrderBy(s => s.Priority))
            {
                var dto = ToDto(group, false);
                CollectMenuItems(group, dto.Children);
                if (group.Granted || (string.IsNullOrWhiteSpace(group.Controller) && dto.Children.Count > 0))
                    menu.Add(dto);
            }

            return new BaseResultDto<List<PermissionMenuDto>>(true, menu);
        }

        private sealed class MenuNode
        {
            public long Id { get; set; }
            public string Name { get; set; }
            public string Label { get; set; }
            public string Area { get; set; }
            public string Controller { get; set; }
            public string Action { get; set; }
            public bool IsMenu { get; set; }
            public int Priority { get; set; }
            public long? ParentId { get; set; }
            public bool Granted { get; set; }
        }

        /// <summary>
        /// فهرست controller/actionهای ناحیه Admin که نقش کاربر جاری به آن‌ها دسترسی دارد (برای غیرفعال‌کردن دکمه‌های افزودن/ویرایش در پنل).
        /// </summary>
        public BaseResultDto MyAdminActions()
        {
            var grants = _context.Permissions
                .Where(s => !s.Deleted && s.Area != null && s.Controller != null && s.Action != null
                            && s.Roles.Any(a => a.Id == _currentUser.RoleId))
                .Select(s => new { s.Area, s.Controller, s.Action })
                .ToList();
            var items = grants
                .Where(s => string.Equals(s.Area, "Admin", System.StringComparison.OrdinalIgnoreCase)
                            && (_currentUser.IsSuperAdmin || !SuperAdminControllers.RequiresPrimaryRole(s.Controller, s.Action)))
                .Select(s => new PermissionActionItemDto { Controller = s.Controller, Action = s.Action })
                .ToList();

            return new BaseResultDto<PermissionActionsDto>(true, new PermissionActionsDto
            {
                Items = items,
                CanLoginToTarantula = items.Count > 0 || grants.Any(p => TarantulaDirectLogin.Matches(p.Area, p.Controller, p.Action))
            });
        }
    }
}
