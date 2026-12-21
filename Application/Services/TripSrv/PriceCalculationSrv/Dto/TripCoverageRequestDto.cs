using Application.Common.Dto.LocationPoint;

namespace Application.Services.TripSrv.PriceCalculationSrv.Dto;

/// <summary>حداقل یک نقطهٔ انتخاب‌شده برای بررسی محدوده، بدون محاسبهٔ کرایه.</summary>
public class TripCoverageRequestDto
{
    public PointDto Origin { get; set; }
    public PointDto Destination { get; set; }
    public PointDto SecondDestination { get; set; }
}
