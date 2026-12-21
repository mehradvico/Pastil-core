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
        var explicitServices = current == null ? dto.OffersDaycare.HasValue : dto.UpdateServices;
        if (explicitServices && !dto.OffersDaycare.HasValue)
        {
            errors.Add(Tuple.Create(Resource.Notification.PansionExplicitDaycareRequired, nameof(dto.OffersDaycare)));
            return errors;
        }
        if (!explicitServices && current != null)
        {
            // Older editors cannot faithfully round-trip all four services and independent prices.
            dto.OffersDaycare = current.IsDaycare != false;
            dto.OffersNormalBoarding = current.OffersNormalBoarding;
            dto.IsInfectious = current.IsInfectious;
            dto.IsNonInfectiousCare = current.IsNonInfectiousCare;
            dto.PansionPrice = dto.PansionPrice > 0 ? dto.PansionPrice : current.PansionPrice;
            dto.SchoolPrice = dto.SchoolPrice > 0 ? dto.SchoolPrice : current.SchoolPrice;
            dto.InfectiousPrice = current.InfectiousPrice;
            dto.TherapeuticPrice = current.TherapeuticPrice;
            if (current.IsDaycare == false && !current.OffersNormalBoarding &&
                current.IsInfectious != current.IsNonInfectiousCare)
            {
                if (current.IsInfectious && current.InfectiousPrice == current.PansionPrice)
                    dto.InfectiousPrice = dto.PansionPrice;
                if (current.IsNonInfectiousCare && current.TherapeuticPrice == current.PansionPrice)
                    dto.TherapeuticPrice = dto.PansionPrice;
            }
        }
        else if (!explicitServices)
        {
            dto.OffersDaycare = dto.IsDaycare == true || (dto.IsDaycare == null && dto.SchoolPrice > 0);
            var offersOvernight = dto.IsDaycare == false || (dto.IsDaycare == null && dto.PansionPrice > 0);
            dto.IsInfectious = offersOvernight && dto.IsInfectious == true;
            dto.IsNonInfectiousCare = offersOvernight && dto.IsNonInfectiousCare == true;
            dto.OffersNormalBoarding = offersOvernight &&
                (dto.OffersNormalBoarding ?? (dto.IsInfectious == false && dto.IsNonInfectiousCare == false));
            dto.InfectiousPrice ??= dto.PansionPrice;
            dto.TherapeuticPrice ??= dto.PansionPrice;
        }

        dto.OffersNormalBoarding ??= current?.OffersNormalBoarding ?? false;
        dto.IsInfectious ??= current?.IsInfectious ?? false;
        dto.IsNonInfectiousCare ??= current?.IsNonInfectiousCare ?? false;
        var hasOvernight = dto.OffersNormalBoarding == true || dto.IsInfectious == true || dto.IsNonInfectiousCare == true;
        if (!hasOvernight && dto.OffersDaycare != true)
            errors.Add(Tuple.Create(Resource.Notification.PansionServiceRequired, nameof(dto.OffersDaycare)));

        dto.IsDaycare = dto.OffersDaycare == true ? (hasOvernight ? (bool?)null : true) : false;

        // Existing drafts can still be priced after a service stops taking new reservations.
        var usesLegacyNightPrice = current == null && !explicitServices && hasOvernight;
        dto.PansionPrice = Rate(dto.OffersNormalBoarding == true || usesLegacyNightPrice, dto.PansionPrice, current?.PansionPrice,
            nameof(dto.PansionPrice), Resource.Notification.PansionPriceMustBeGreaterThanZero);
        dto.InfectiousPrice = Rate(dto.IsInfectious == true, dto.InfectiousPrice, current?.InfectiousPrice,
            nameof(dto.InfectiousPrice), Resource.Notification.PansionInfectiousPriceRequired);
        dto.TherapeuticPrice = Rate(dto.IsNonInfectiousCare == true, dto.TherapeuticPrice, current?.TherapeuticPrice,
            nameof(dto.TherapeuticPrice), Resource.Notification.PansionTherapeuticPriceRequired);
        dto.SchoolPrice = Rate(dto.OffersDaycare == true, dto.SchoolPrice, current?.SchoolPrice,
            nameof(dto.SchoolPrice), Resource.Notification.PansionSchoolPriceMustBeGreaterThanZero);
        return errors;

        double Rate(bool enabled, double? requested, double? stored, string field, string message)
        {
            if (!enabled) return stored ?? 0;
            var price = requested ?? stored ?? 0;
            if (!double.IsFinite(price) || price <= 0)
                errors.Add(Tuple.Create(message, field));
            return price;
        }
    }
}
