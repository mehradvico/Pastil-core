using Microsoft.EntityFrameworkCore;
using Persistence.Interface;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed class HesabfaCatalogItem
    {
        public string RowKey { get; set; }
        public long ProviderId { get; set; }
        public string ProviderName { get; set; }
        public string VenueKind { get; set; }
        public long VenueId { get; set; }
        public string VenueName { get; set; }
        public string Name { get; set; }
        public int ItemType { get; set; }
        public string Unit { get; set; }
        public decimal Price { get; set; }
    }

    public sealed class HesabfaCatalogProgress
    {
        public string RunId { get; set; }
        public string JobId { get; set; }
        public string Status { get; set; }
        public DateTime QueuedAtUtc { get; set; }
        public DateTime? FinishedAtUtc { get; set; }
        public int Total { get; set; }
        public int Processed { get; set; }
        public int Created { get; set; }
        public int Updated { get; set; }
        public int Existing { get; set; }
        public int Deactivated { get; set; }
        public string LastError { get; set; }
    }

    public sealed class HesabfaCatalogReader
    {
        private readonly IDataBaseContext _db;
        public HesabfaCatalogReader(IDataBaseContext db) => _db = db;

        public async Task<List<HesabfaCatalogItem>> ReadAsync(CancellationToken ct)
        {
            // One shared embedded SQL projection also drives the operational bootstrap.
            if (_db is not DbContext context) throw new HesabfaException("اتصال دیتابیس کاتالوگ در دسترس نیست.");
            using var resource = typeof(HesabfaCatalogReader).Assembly.GetManifestResourceStream("Application.HesabfaSellableCatalog.sql")
                ?? throw new HesabfaException("کوئری کاتالوگ در خروجی برنامه موجود نیست.");
            using var text = new StreamReader(resource);
            var sql = await text.ReadToEndAsync(ct);
            var connection = context.Database.GetDbConnection();
            var opened = connection.State != ConnectionState.Open;
            try
            {
                if (opened) await connection.OpenAsync(ct);
                using var command = connection.CreateCommand();
                command.CommandText = sql; command.CommandTimeout = 60;
                using var reader = await command.ExecuteReaderAsync(ct);
                var rows = new List<HesabfaCatalogItem>();
                while (await reader.ReadAsync(ct))
                {
                    rows.Add(new HesabfaCatalogItem { RowKey = reader.GetString(0), ProviderId = reader.GetInt64(1),
                        VenueKind = reader.GetString(2), VenueId = reader.GetInt64(3), VenueName = reader.IsDBNull(4) ? "" : reader.GetString(4),
                        Name = reader.IsDBNull(5) ? "" : reader.GetString(5), ItemType = reader.GetInt32(6),
                        Unit = reader.GetString(7), Price = reader.GetDecimal(8),
                        ProviderName = reader.IsDBNull(9) ? "" : reader.GetString(9) });
                    if (rows.Count > 50000) throw new HesabfaException("کاتالوگ از سقف ۵۰هزار قلم انتقال بیشتر است.");
                }
                return rows;
            }
            finally { if (opened) await connection.CloseAsync(); }
        }
    }
}
