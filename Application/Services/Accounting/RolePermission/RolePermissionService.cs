using Application.Common.Dto.Result;
using Application.Services.Accounting.RolePermission.Dto;
using Application.Services.Accounting.RolePermission.Iface;
using AutoMapper;
using Microsoft.EntityFrameworkCore;
using Application.Common.Interface;
using Application.Common.Security;
using Application.Services.Accounting.TicketSrv;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Application.Services.Accounting.RolePermission
{
    public class RolePermissionService : IRolePermissionService
    {
        private readonly IDataBaseContext _context;
        private readonly IMapper mapper;

        public RolePermissionService(IDataBaseContext _context, IMapper mapper)
        {
            this._context = _context;
            this.mapper = mapper;

        }
        public async Task<BaseResultDto> FindAsyncDto(long id)
        {
            var rolePermission = await _context.Roles.Include(s => s.Permissions).FirstOrDefaultAsync(s => s.Id.Equals(id));
            if (rolePermission == null)
            {
                return new BaseResultDto(false, val: Resource.Notification.ResourceNotFind);
            }
            else
            {
                return new BaseResultDto<RolePermissionDto>(true, mapper.Map<RolePermissionDto>(rolePermission));

            }
        }

        public async Task<BaseResultDto> InsertAndUpdateAsyncDto(RolePermissionDto dto)
        {
            try
            {
                if (dto != null)
                {
                    var role = await _context.Roles.AsTracking().Include(s => s.Permissions).FirstOrDefaultAsync(s => s.Id.Equals(dto.RoleDto.Id));
                    if (role != null)
                    {
                        if (SuperAdminIdentity.IsPrimaryRole(role.Id))
                            return new BaseResultDto(false, Resource.Notification.AccessDenied);

                        foreach (var permission in role.Permissions.Where(p => !dto.PermissionsDto.Any(s => s.Id == p.Id)).ToList())
                        {
                            role.Permissions.Remove(permission);
                        }
                        foreach (var permissionsDto in dto.PermissionsDto)
                        {
                            if (!role.Permissions.Any(s => s.Id == permissionsDto.Id))
                            {
                                var perEntity = _context.Permissions.FirstOrDefault(s => s.Id == permissionsDto.Id);
                                if (perEntity != null)
                                    role.Permissions.Add(perEntity);
                            }
                        }
                        if (SuperAdminIdentity.AdminRoleIds.Contains(role.Id) ||
                            role.Permissions.Any(p => !p.Deleted && p.Area == "Admin" && p.Action != null))
                        {
                            var supportPermissions = await _context.Permissions.AsTracking()
                                .Where(p => p.Area == "Admin" && (p.Controller == "Ticket" ||
                                    p.Controller == "TicketAdmin" || p.Controller == "TicketMessage"))
                                .ToListAsync();
                            foreach (var permission in supportPermissions.Where(TicketAccessRules.IsSharedSupportPermission))
                                if (role.Permissions.All(p => p.Id != permission.Id))
                                    role.Permissions.Add(permission);
                        }
                        await _context.SaveChangesAsync();
                        return new BaseResultDto(true);
                    }
                }
                return new BaseResultDto(false, val: Resource.Notification.ResourceNotFind);

            }
            catch (Exception e)
            {
                return new BaseResultDto(false, val: Application.Common.Helpers.ExceptionResultHelper.ToClientMessage(e));
            }
        }
    }
}
