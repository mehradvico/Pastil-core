using Application.Common.Dto.Input;
using Application.Common.Dto.Result;
using Application.Common.Service;
using Application.Common.Security;
using Application.Services.Accounting.RoleSrv.Iface;
using Application.Services.Dto;
using AutoMapper;
using Entities.Entities.Security;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using System.Linq;
using System;
using System.Threading.Tasks;

namespace Application.Services.RoleSrv
{
    public class RoleService : CommonSrv<Role, RoleDto>, IRoleService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;

        public RoleService(IDataBaseContext _context, IMapper mapper) : base(_context, mapper)
        {
            this._context = _context;
            this.mapper = mapper;
        }

        public override Task<BaseResultDto<RoleDto>> InsertAsyncDto(RoleDto dto) =>
            dto != null && (SuperAdminIdentity.IsPrimaryRole(dto.Id) ||
                string.Equals(dto.Label?.Trim(), SuperAdminIdentity.PrimaryRoleLabel, StringComparison.OrdinalIgnoreCase))
                ? Task.FromResult(new BaseResultDto<RoleDto>(false, Resource.Notification.AccessDenied, null))
                : base.InsertAsyncDto(dto);

        public override BaseResultDto UpdateDto(RoleDto dto) =>
            dto != null && !SuperAdminIdentity.IsPrimaryRole(dto.Id) &&
                string.Equals(dto.Label?.Trim(), SuperAdminIdentity.PrimaryRoleLabel, StringComparison.OrdinalIgnoreCase)
                ? new BaseResultDto(false, val1: Resource.Notification.DuplicateValue, val2: nameof(dto.Label))
                : base.UpdateDto(dto);

        public override BaseResultDto DeleteDto(long id) =>
            SuperAdminIdentity.AdminRoleIds.Contains(id)
                ? new BaseResultDto(false, Resource.Notification.AccessDenied)
                : base.DeleteDto(id);

        public BaseResultDto InsertRolePermission(long roleId, long permissionId)
        {
            var role = _context.Roles.Find(roleId);
            var permission = _context.Permissions.AsTracking().Include(s => s.Roles).FirstOrDefault(s => s.Id == permissionId);
            if (role != null && permission != null)
            {
                if (permission.Roles.Any(s => s.Id == roleId))
                {
                    return new BaseResultDto(false, val1: Resource.Notification.DuplicateValue, val2: nameof(permissionId));
                }
                permission.Roles.Add(role);
                _context.SaveChanges();
                return new BaseResultDto(true);
            }
            else
            {
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            }
        }
        public BaseResultDto DeleteRolePermission(long roleId, long permissionId)
        {
            if (SuperAdminIdentity.IsPrimaryRole(roleId))
                return new BaseResultDto(false, Resource.Notification.AccessDenied);
            var role = _context.Roles.Find(roleId);
            var permission = _context.Permissions.Include(s => s.Roles).FirstOrDefault(s => s.Id == permissionId);
            if (role != null && permission != null)
            {
                permission.Roles.Remove(role);
                _context.SaveChanges();
                return new BaseResultDto(true);
            }
            else
            {
                return new BaseResultDto(false, val: Resource.Notification.InvalidData);
            }
        }

        public BaseSearchDto<RoleDto> Search(BaseInputDto baseSearchDto)
        {
            var model = _context.Roles.AsQueryable();
            if (!string.IsNullOrEmpty(baseSearchDto.Q))
            {
                model = model.Where(s => s.Name.Contains(baseSearchDto.Q));
            }
            return new BaseSearchDto<Role, RoleDto>(baseSearchDto, model, mapper);
        }
    }
}
