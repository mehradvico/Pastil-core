using Application.Services.PansionSrvs.PansionSrv.Dto;
using Entities.Entities.PansionField;
using System;
using System.Collections.Generic;

namespace Application.Services.PansionSrvs.PansionSrv;

internal static class PansionProfileRules
{
    public static List<Tuple<string, string>> ValidateServices(PansionDto dto, Pansion current)
    {
        var errors = new List<Tuple<string, string>>();
        if (!dto.IsDaycare.HasValue || (current != null && dto.IsDaycare.Value != current.IsDaycare))
        {
            errors.Add(Tuple.Create(Resource.Notification.PansionSeparateDaycareProfile, nameof(dto.IsDaycare)));
            return errors;
        }

        dto.IsInfectious ??= current?.IsInfectious ?? false;
        dto.IsNonInfectiousCare ??= current?.IsNonInfectiousCare ?? false;

        if (dto.IsDaycare.Value)
        {
            // Some existing daycares already restrict admission to infectious pets.
            if (dto.OffersNormalBoarding == true || dto.IsNonInfectiousCare == true ||
                (dto.IsInfectious == true && current?.IsInfectious != true))
                errors.Add(Tuple.Create(Resource.Notification.PansionOvernightServicesOnly, nameof(dto.IsDaycare)));

            dto.OffersNormalBoarding = false;
            dto.PansionPrice = current?.PansionPrice ?? 0;
            if (dto.SchoolPrice <= 0)
                errors.Add(Tuple.Create(Resource.Notification.PansionSchoolPriceMustBeGreaterThanZero, nameof(dto.SchoolPrice)));
            return errors;
        }

        // A single-choice client cannot represent a mixed profile when it edits the address or price.
        if (!dto.OffersNormalBoarding.HasValue && current != null && HasMultipleServices(current))
        {
            dto.OffersNormalBoarding = current.OffersNormalBoarding;
            dto.IsInfectious = current.IsInfectious;
            dto.IsNonInfectiousCare = current.IsNonInfectiousCare;
        }
        dto.OffersNormalBoarding ??= dto.IsInfectious == false && dto.IsNonInfectiousCare == false;
        if (dto.OffersNormalBoarding == false && dto.IsInfectious == false && dto.IsNonInfectiousCare == false)
            errors.Add(Tuple.Create(Resource.Notification.PansionBoardingServiceRequired, nameof(dto.OffersNormalBoarding)));

        // Payment can still reprice an earlier hourly reservation at this profile's original rate.
        dto.SchoolPrice = current?.SchoolPrice ?? 0;
        if (dto.PansionPrice <= 0)
            errors.Add(Tuple.Create(Resource.Notification.PansionPriceMustBeGreaterThanZero, nameof(dto.PansionPrice)));
        return errors;
    }

    private static bool HasMultipleServices(Pansion pansion) =>
        (pansion.OffersNormalBoarding && (pansion.IsInfectious || pansion.IsNonInfectiousCare)) ||
        (pansion.IsInfectious && pansion.IsNonInfectiousCare);
}
