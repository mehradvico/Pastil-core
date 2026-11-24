using Application.Common.Enumerable;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.MarketingSrv
{
    public partial class MessageAutomationService
    {
        private async Task CollectGrowthAsync(DateTime now, CancellationToken ct)
        {
            var dayAgo = now.AddDays(-1);
            var refunds = await _context.Wallets.AsNoTracking().Where(w => !w.Deleted && !w.Painding && w.IsIncrease && w.CreateDate >= now.AddDays(-10) && w.CreateDate <= now.AddDays(-3) &&
                (w.ProductOrderId != null || w.ClinicReserveId != null || w.CoachReserveId != null || w.GroomerReserveId != null || w.PansionReserveId != null))
                .Select(w => new { w.Id, w.UserId, w.CreateDate }).ToListAsync(ct);
            foreach (var refund in refunds.GroupBy(w => w.UserId).Select(g => g.OrderByDescending(w => w.CreateDate).First()))
            {
                if (await _context.Wallets.AnyAsync(w => w.UserId == refund.UserId && !w.Deleted && !w.Painding && !w.IsIncrease && w.CreateDate > refund.CreateDate, ct)) continue;
                var balance = await _context.Wallets.Where(w => w.UserId == refund.UserId && !w.Deleted && !w.Painding).SumAsync(w => (double?)(w.IsIncrease ? w.Amount : -w.Amount), ct) ?? 0;
                if (balance > 0) Add("PushAutomationPAY2", refund.UserId, "refund-balance:" + refund.Id, "/wallet", marketing: true, priority: 30, tokens: new[] { MessageAutomationRules.Amount(balance) });
            }

            var likedOffers = await _context.ProductLikes.AsNoTracking().Where(l => l.Product.Active && !l.Product.Deleted).Select(l => new
            {
                l.UserId, l.ProductId, l.Product.Name,
                Offer = _context.ProductItems.Where(i => i.ProductId == l.ProductId && i.Active && i.SystemActive && !i.Deleted && i.Quantity > 0 &&
                    i.DiscountPercent > 0 && (i.DiscountEndDate == null || i.DiscountEndDate > now) && i.Store.Active && !i.Store.Deleted && i.Store.Approved)
                    .OrderByDescending(i => i.DiscountPercent).Select(i => new { i.DiscountPercent, i.DiscountEndDate }).FirstOrDefault()
            }).ToListAsync(ct);
            foreach (var offer in likedOffers.Where(x => x.Offer != null))
                Add("PushAutomationSTO6", offer.UserId, $"liked-offer:{offer.ProductId}:{offer.Offer.DiscountPercent}:{offer.Offer.DiscountEndDate?.Ticks}", "/store/products/" + offer.ProductId,
                    marketing: true, priority: 60, tokens: new[] { offer.Name, offer.Offer.DiscountPercent.ToString() });

            var waitingProducts = await _context.ProductStockAlerts.AsNoTracking().Where(a => a.IsActive && a.NotifiedDate == null)
                .GroupBy(a => a.ProductId).Where(g => g.Count() >= 3).Select(g => new { ProductId = g.Key, Count = g.Count() }).ToListAsync(ct);
            foreach (var product in waitingProducts)
            {
                var stores = await _context.ProductItems.AsNoTracking().Where(i => i.ProductId == product.ProductId && !i.Deleted && i.Active && i.Quantity == 0 && i.Store.Active && !i.Store.Deleted)
                    .SelectMany(i => i.Store.Users.Select(u => new { u.Id, i.Product.Name })).Distinct().ToListAsync(ct);
                foreach (var owner in stores)
                    Add("PushAutomationPRV11", owner.Id, "stock-demand:" + product.ProductId + ":" + MessageAutomationRules.DateKey(now), "/sellerProfile", marketing: true,
                        tokens: new[] { product.Count.ToString(), owner.Name });
            }

            var questions = await _context.DiscussionQuestions.AsNoTracking().Where(q => !q.Deleted && q.Active && q.AdminConfirm == true && q.AnswerCount == 0 && q.CreateDate >= now.AddDays(-2) && q.CreateDate <= now.AddHours(-4))
                .Select(q => new { q.Id, q.ProductId, q.Product.Name }).ToListAsync(ct);
            foreach (var question in questions)
            {
                var owners = await _context.ProductItems.AsNoTracking().Where(i => i.ProductId == question.ProductId && !i.Deleted && i.Active && i.Store.Active && !i.Store.Deleted)
                    .SelectMany(i => i.Store.Users.Select(u => u.Id)).Distinct().ToListAsync(ct);
                foreach (var owner in owners)
                    Add("PushAutomationPRV5", owner, "product-question:" + question.Id, "/sellerProfile", marketing: true,
                        valid: () => _context.DiscussionQuestions.AnyAsync(q => q.Id == question.Id && !q.Deleted && q.AnswerCount == 0, ct), tokens: new[] { question.Name });
            }

            var storeProfiles = await _context.Stores.AsNoTracking().Where(s => s.Active && s.Approved && !s.Deleted && s.CreateDate >= now.AddDays(-14) && s.CreateDate <= dayAgo &&
                !_context.ProductItems.Any(i => i.StoreId == s.Id && i.Active && i.SystemActive && !i.Deleted && i.Quantity > 0))
                .Select(s => new { s.Id, s.Name, Users = s.Users.Select(u => u.Id).ToList() }).ToListAsync(ct);
            foreach (var s in storeProfiles)
                foreach (var user in s.Users.Distinct())
                    Add("PushAutomationStoreProfileIncomplete", user, "store-profile:" + s.Id, "/sellerProfile", marketing: true, tokens: new[] { s.Name });

            var prescriptions = await _context.OnlinePrescriptions.AsNoTracking().Where(p => !p.Deleted && p.CreateDate >= dayAgo)
                .Select(p => new { p.Id, UserId = p.ClinicReserveId != null ? p.ClinicReserve.BookerId : p.ConsultationPurchase.UserId }).ToListAsync(ct);
            foreach (var p in prescriptions)
                Add("PushAutomationCRS3", p.UserId, "prescription:" + p.Id, "/reserve", marketing: true, priority: 70, tokens: new[] { "پتت" });

            var puppies = await _context.UserPets.AsNoTracking().Where(p => p.Active && !p.Deleted && p.Birthday > now.AddYears(-1) && p.Birthday <= now &&
                (p.Pet.Label == "dog" || p.Pet.Name == "سگ") && !_context.CoachReserves.Any(r => r.UserPetId == p.Id && !r.IsCancel) && !_context.SchoolReserves.Any(r => r.UserPetId == p.Id && !r.IsCancel))
                .Select(p => new { p.Id, p.UserId, p.Name }).ToListAsync(ct);
            foreach (var p in puppies)
                Add("PushAutomationCRS4", p.UserId, "puppy-training:" + p.Id, "/coach", marketing: true, priority: 70, tokens: new[] { p.Name });

            var clinicTrips = await _context.ClinicReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.Status == 1 && r.OwnerDecision == 2 && r.Mode != 37 &&
                r.OwnerDecisionDate >= dayAgo && r.OwnerDecisionDate <= now.AddHours(-1) && r.DoDate > now && !_context.Trips.Any(t => t.ClinicReserveId == r.Id))
                .Select(r => new { r.Id, r.BookerId, Pet = r.UserPet.Name, Venue = r.Clinic.Name }).ToListAsync(ct);
            foreach (var r in clinicTrips)
                Add("PushAutomationCRS1", r.BookerId, "clinic-trip:" + r.Id, "/reserve", marketing: true, priority: 70, tokens: new[] { r.Pet, r.Venue });
            var groomerTrips = await _context.GroomerReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.Status == 1 && r.OwnerDecision == 2 &&
                r.OwnerDecisionDate >= dayAgo && r.OwnerDecisionDate <= now.AddHours(-1) && r.DoDate > now && !_context.Trips.Any(t => t.GroomerReserveId == r.Id))
                .Select(r => new { r.Id, r.BookerId, Pet = r.UserPet.Name, Venue = r.Groomer.Name }).ToListAsync(ct);
            foreach (var r in groomerTrips)
                Add("PushAutomationCRS1", r.BookerId, "groomer-trip:" + r.Id, "/reserve", marketing: true, priority: 70, tokens: new[] { r.Pet, r.Venue });
            var coachTrips = await _context.CoachReserves.AsNoTracking().Where(r => r.IsReserved && !r.IsCancel && r.Status == 1 && r.OwnerDecision == 2 && r.Mode != 37 &&
                r.OwnerDecisionDate >= dayAgo && r.OwnerDecisionDate <= now.AddHours(-1) && r.DoDate > now && !_context.Trips.Any(t => t.CoachReserveId == r.Id))
                .Select(r => new { r.Id, r.BookerId, Pet = r.UserPet.Name, Venue = r.Coach.Name }).ToListAsync(ct);
            foreach (var r in coachTrips)
                Add("PushAutomationCRS1", r.BookerId, "coach-trip:" + r.Id, "/reserve", marketing: true, priority: 70, tokens: new[] { r.Pet, r.Venue });
        }
    }
}
