using System;

namespace Application.Services.Accounting.DriverSrv.Dto;

public class DriverOnlineStatusDto
{
    public bool Online { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
}
