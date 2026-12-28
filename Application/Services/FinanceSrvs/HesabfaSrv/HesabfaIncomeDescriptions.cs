using Application.Common.Interface;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Application.Services.FinanceSrvs.HesabfaSrv
{
    public sealed record HesabfaIncomeDescription(string Summary, string Detail);

    public static class HesabfaIncomeDescriptions
    {
        // Both receipt/save2 description fields accept fewer than 200 UTF-16 code units.
        private const int MaxLength = 199;

        private static HesabfaIncomeDescription Format(string caption, string fullText)
        {
            if (caption.Length <= MaxLength)
            {
                var separator = fullText.IndexOf(" | ", StringComparison.Ordinal);
                var body = separator < 0 ? fullText : fullText[(separator + 3)..];
                var detail = fullText.Length <= MaxLength ? fullText : body.Length <= MaxLength ? body : caption;
                return new(caption, detail);
            }

            const string more = "… (ادامه در ریز رسید)";
            var split = BreakAt(caption, MaxLength - more.Length);
            var rest = caption[split..].TrimStart(' ', '،', '|');
            const string inPastil = "… (ادامه در پاستیل)";
            var detailText = rest.Length <= MaxLength ? rest : rest[..BreakAt(rest, MaxLength - inPastil.Length)] + inPastil;
            return new(caption[..split].TrimEnd(' ', '،', '|') + more, detailText);
        }

        private static int BreakAt(string text, int limit)
        {
            var boundary = text.LastIndexOf('،', limit);
            if (boundary < limit / 2) boundary = text.LastIndexOf(' ', limit);
            if (boundary > 0) return boundary;
            return char.IsLowSurrogate(text[limit]) ? limit - 1 : limit;
        }

        public static async Task<Dictionary<string, HesabfaIncomeDescription>> ReadAsync(IDataBaseContext db,
            IReadOnlyCollection<string> keys, CancellationToken ct)
        {
            var descriptions = new Dictionary<string, HesabfaIncomeDescription>(StringComparer.Ordinal);
            if (keys.Count == 0) return descriptions;
            if (db is not DbContext context) throw new HesabfaException("اتصال دیتابیس شرح درآمد در دسترس نیست.");
            using var resource = typeof(HesabfaIncomeDescriptions).Assembly.GetManifestResourceStream("Application.HesabfaIncomeDescriptions.sql")
                ?? throw new HesabfaException("کوئری شرح درآمد در خروجی برنامه موجود نیست.");
            using var text = new StreamReader(resource);
            var connection = context.Database.GetDbConnection();
            var opened = connection.State != ConnectionState.Open;
            try
            {
                if (opened) await connection.OpenAsync(ct);
                using var command = connection.CreateCommand();
                command.CommandText = await text.ReadToEndAsync(ct);
                var ids = command.CreateParameter();
                ids.ParameterName = "@sourceKeys";
                ids.DbType = DbType.String;
                ids.Size = -1;
                ids.Value = JsonSerializer.Serialize(keys);
                command.Parameters.Add(ids);
                using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    descriptions.Add(reader.GetString(0), Format(reader.GetString(1), reader.GetString(2)));
            }
            finally { if (opened) await connection.CloseAsync(); }
            if (descriptions.Count != keys.Count)
                throw new HesabfaException("جزئیات یکی از منابع رسید درآمد در دسترس نیست.");
            return descriptions;
        }
    }
}
