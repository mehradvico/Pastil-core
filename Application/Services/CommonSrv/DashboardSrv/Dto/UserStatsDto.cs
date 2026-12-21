using System;
using System.Collections.Generic;

namespace Application.Services.CommonSrv.DashboardSrv.Dto;

public class UserStatsDto
{
    public int Total { get; set; }
    public int UserPetCount { get; set; }
    public int Today { get; set; }
    public int Last24Hours { get; set; }
    public int Last7Days { get; set; }
    public int Last30Days { get; set; }
    public int Previous30Days { get; set; }
    public int Orders { get; set; }
    public int ClinicReserves { get; set; }
    public int GroomerReserves { get; set; }
    public int CoachReserves { get; set; }
    public int PansionReserves { get; set; }
    public int SchoolReserves { get; set; }
    public List<string> RecentProfilePhotos { get; set; } = new();
    public List<RecentPetPhotoDto> RecentPetPhotos { get; set; } = new();
    public System.DateTime ServerNow { get; set; }
}
