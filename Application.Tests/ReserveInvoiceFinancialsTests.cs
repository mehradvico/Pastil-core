using Application.Services.ReserveCompleteSrv;
using ClosedXML.Excel;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace Application.Tests;

public class ReserveInvoiceFinancialsTests
{
    [Fact]
    public void Rial_header_and_each_line_are_normalized_once_and_final_remains_independent()
    {
        var result = ReserveInvoiceFinancialRules.Normalize(new ReserveInvoiceFinancialDraft
        {
            InvoiceCurrency = "IRR", Subtotal = 56640000m, TaxAmount = 5664000m, TaxPercent = 10m,
            DiscountAmount = 0m, FinalAmount = 62304000m,
            Items = [new() { Name = "ویزیت", Quantity = 1, UnitPrice = 9600000, NetAmount = 9600000,
                TaxAmount = 960000, TotalAmount = 10560000, MatchedPackageId = 165 }]
        });
        Assert.Equal(5664000m, result.Subtotal);
        Assert.Equal(566400m, result.TaxAmount);
        Assert.Equal(6230400m, result.FinalAmount);
        Assert.Equal(10m, result.TaxPercent);
        var line = Assert.Single(result.Items);
        Assert.Equal(960000m, line.UnitPrice);
        Assert.Equal(1056000m, line.TotalAmount);
        Assert.Equal(165, line.MatchedPackageId);
    }

    [Fact]
    public void Missing_tax_is_unknown_and_not_silently_zero()
    {
        var result = ReserveInvoiceFinancialRules.Normalize(new() { FinalAmount = 500m });
        Assert.Null(result.TaxAmount);
        Assert.Null(result.TaxPercent);
        Assert.Null(result.DiscountAmount);
    }

    [Fact]
    public void Confirming_normalized_output_does_not_convert_rial_again()
    {
        var suggestion = ReserveInvoiceFinancialRules.Normalize(new() { InvoiceCurrency = "IRR", FinalAmount = 62304000m });
        var confirmed = ReserveInvoiceFinancialRules.Normalize(suggestion);
        Assert.Equal(6230400m, confirmed.FinalAmount);
        Assert.Equal("IRR", confirmed.InvoiceCurrency);
        Assert.Equal("IRT", confirmed.AmountsCurrency);
    }

    [Theory]
    [InlineData("USD", 1, null)]
    [InlineData("IRT", -1, null)]
    [InlineData("IRT", 1, 101)]
    public void Invalid_currency_negative_money_or_tax_percent_is_rejected(string currency, int final, int? percent)
    {
        Assert.Throws<InvoiceDataException>(() => ReserveInvoiceFinancialRules.Normalize(new()
            { InvoiceCurrency = currency, FinalAmount = final, TaxPercent = percent }));
    }

    [Fact]
    public void Ai_output_cannot_propose_unknown_catalog_packages()
    {
        var result = ReserveInvoiceFinancialRules.ParseSuggestion(
            """{"subtotal":1000,"taxAmount":100,"taxPercent":10,"finalAmount":1100,"items":[{"name":"a","packageId":999,"price":1100}]}""",
            "IRR", new HashSet<long> { 165 });
        Assert.Equal(110m, result.FinalAmount);
        Assert.Null(Assert.Single(result.Items).MatchedPackageId);
        Assert.Equal(110m, Assert.Single(result.Items).TotalAmount);
        Assert.True(result.RequiresConfirmation);
    }

    [Fact]
    public void Persian_invoice_strings_keep_the_seven_printed_prices_and_convert_rial_once()
    {
        const string json = """
        {"subtotal":"۵۶٬۶۴۰٬۰۰۰ ریال","taxAmount":"٥٬٦٦٤٬٠٠٠","finalAmount":"62,304,000",
         "items":[
          {"name":"ویزیت","netAmount":"۹٬۶۰۰٬۰۰۰","matchedPackageId":"۱۶۵"},
          {"name":"نمونه برداری خونگیری","netAmount":"۲٬۸۹۰٬۰۰۰"},
          {"name":"نمونه برداری تخصصی پوست اسکرپینگ و لام تماسی","netAmount":"۴٬۵۰۰٬۰۰۰"},
          {"name":"CBC (پ)","netAmount":"۷٬۰۰۰٬۰۰۰"},
          {"name":"سیتولوژی تماسی پوست (پ)","netAmount":"۱۶٬۰۰۰٬۰۰۰"},
          {"name":"گسترش مستقیم (پ)","netAmount":"۶٬۶۵۰٬۰۰۰"},
          {"name":"سیتولوژی گوش (پ)","netAmount":"۱۰٬۰۰۰٬۰۰۰"}]}
        """;
        var draft = ReserveInvoiceFinancialRules.ParseSuggestion(json, "IRR", new HashSet<long> { 165 });
        Assert.Equal(6230400m, draft.FinalAmount);
        Assert.Equal(5664000m, draft.Subtotal);
        Assert.Equal(566400m, draft.TaxAmount);
        Assert.Equal(165L, draft.Items[0].MatchedPackageId);
        Assert.Equal(new decimal?[] { 960000, 289000, 450000, 700000, 1600000, 665000, 1000000 },
            draft.Items.Select(i => i.NetAmount));
        Assert.All(draft.Items, i => { Assert.Null(i.TotalAmount); Assert.Null(i.TaxAmount); });

        ReserveInvoicePackageMatcher.AttachSuggestions(draft, [
            new(165, "ویزیت کلی", "ویزیت", 1056000), new(212, "نمونه‌برداری خونگیری", "آزمایشگاه", 317900),
            new(667, "نمونه برداری تخصصی پوست و لام تماسی", "آزمایشگاه", 495000),
            new(197, "آزمایش CBC", "آزمایشگاه", 770000), new(669, "سیتولوژی پوست", "آزمایشگاه", 1760000),
            new(670, "گسترش مستقیم", "آزمایشگاه", 731500), new(671, "سیتولوژی گوش", "آزمایشگاه", 1100000)]);
        Assert.Equal(new long?[] { 165, 212, 667, 197, 669, 670, 671 }, draft.Items.Select(r => r.MatchedPackageId));
        Assert.All(draft.Items, r => Assert.Equal("netAmount", r.Suggestion.AmountSource));
    }

    [Fact]
    public void Suggestion_preserves_printed_zero_and_decimals_without_guessing_ambiguous_numbers()
    {
        const string json = """
        {"discountAmount":"۰","taxPercent":"۹٫۵٪","items":[
          {"name":"خدمت","quantity":"۲٫۵","unitPrice":"۱٬۲۳۴٫۵۰ تومان","totalAmount":"12,34"},
          {"name":"مبهم","netAmount":"۱۰۰ تا ۲۰۰","unitPrice":"۹۰۰ ریال"},
          {"name":"رایگان","price":"٠"}]}
        """;
        var result = ReserveInvoiceFinancialRules.ParseSuggestion(json, "IRT", new HashSet<long>());
        Assert.Equal(0m, result.DiscountAmount);
        Assert.Equal(9.5m, result.TaxPercent);
        Assert.Equal(2.5m, result.Items[0].Quantity);
        Assert.Equal(1234.5m, result.Items[0].UnitPrice);
        Assert.Null(result.Items[0].TotalAmount);
        Assert.Null(result.Items[1].NetAmount);
        Assert.Null(result.Items[1].UnitPrice);
        Assert.Equal(0m, result.Items[2].Price);
        Assert.Null(result.FinalAmount);
    }

    [Fact]
    public void Out_of_range_ocr_field_preserves_other_prices_but_confirmation_still_validates_edits()
    {
        var result = ReserveInvoiceFinancialRules.ParseSuggestion(
            """{"taxPercent":110,"items":[{"name":"اصلاح","quantity":0,"netAmount":450000,"unitPrice":-12}]}""",
            "IRT", new HashSet<long>());
        var row = Assert.Single(result.Items);
        Assert.Equal(450000m, row.NetAmount);
        Assert.Null(result.TaxPercent);
        Assert.Null(row.Quantity);
        Assert.Null(row.UnitPrice);
        Assert.Contains("INVOICE_NUMBER_UNREADABLE", result.Warnings);
        row.UnitPrice = -12;
        Assert.Throws<InvoiceDataException>(() => ReserveInvoiceFinancialRules.Normalize(result));
    }

    [Fact]
    public void Service_name_distinguishes_same_named_packages_without_matching_by_price()
    {
        var invoice = ReserveInvoiceFinancialRules.Normalize(new() { Items = [
            new() { Name = "حمام ویژه", UnitPrice = 300000, MatchedPackageId = 2 },
            new() { Name = "ویژه", UnitPrice = 300000, MatchedPackageId = 2 }
        ]});
        ReserveInvoicePackageMatcher.AttachSuggestions(invoice, [
            new(1, "ویژه", "حمام", 280000), new(2, "ویژه", "کوتاهی مو", 300000)]);
        Assert.Equal(1L, invoice.Items[0].MatchedPackageId);
        Assert.Null(invoice.Items[1].MatchedPackageId);
        Assert.Equal(300000m, invoice.Items[0].Suggestion.DisplayAmount);
    }

    [Fact]
    public void Clear_model_alias_keeps_its_scoped_price_and_duplicate_aliases_need_review()
    {
        var draft = ReserveInvoiceFinancialRules.Normalize(new() { Items = [
            new() { Name = "Blood count", MatchedPackageId = 7 },
            new() { Name = "Ear cleaning", MatchedPackageId = 8 }
        ]});
        ReserveInvoicePackageMatcher.AttachSuggestions(draft, [
            new(7, "شمارش کامل خون", "آزمایشگاه", 770000), new(8, "شستشوی گوش", "آرایشگاه", 180000),
            new(9, "شستشوی گوش", "کلینیک", 220000)]);
        Assert.Equal(7L, draft.Items[0].MatchedPackageId);
        Assert.Equal("model", draft.Items[0].Suggestion.MatchSource);
        Assert.Equal(770000m, draft.Items[0].Suggestion.DisplayAmount);
        Assert.Null(draft.Items[1].MatchedPackageId);
        Assert.Equal(new long[] { 8, 9 }, draft.Items[1].Suggestion.Candidates.Select(c => c.Id).Order());
    }

    [Fact]
    public void Workbook_reads_cached_formula_values_without_calculating_them()
    {
        using var memory = new MemoryStream();
        using (var book = new XLWorkbook())
        {
            var sheet = book.AddWorksheet("Invoice");
            sheet.Cell("A1").Value = "جمع کل";
            sheet.Cell("B1").Value = 62304000;
            sheet.Cell("A2").Value = "name";
            sheet.Cell("B2").FormulaA1 = "1+1";
            book.SaveAs(memory, new SaveOptions { EvaluateFormulasBeforeSaving = false });
        }
        var result = ReserveInvoiceWorkbookReader.Read(memory.ToArray());
        Assert.Contains("جمع کل", result.Text);
        Assert.Contains("62304000", result.Text);
        Assert.DoesNotContain("1+1", result.Text);
        Assert.Contains("SPREADSHEET_CACHED_FORMULAS", result.Warnings);
    }

    [Theory]
    [InlineData("xl/vbaProject.bin")]
    [InlineData("xl/externalLinks/externalLink1.xml")]
    public void Workbook_rejects_external_links_and_macro_parts(string partName)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            using var writer = new StreamWriter(zip.CreateEntry(partName).Open(), Encoding.UTF8);
            writer.Write("not executable");
        }
        var ex = Assert.Throws<InvoiceDataException>(() => ReserveInvoiceWorkbookReader.Read(memory.ToArray()));
        Assert.Equal("INVOICE_WORKBOOK_ACTIVE_CONTENT", ex.Code);
    }

    [Fact]
    public void Workbook_without_any_readable_values_is_rejected()
    {
        using var memory = new MemoryStream();
        using (var book = new XLWorkbook())
        {
            book.AddWorksheet("Empty");
            book.SaveAs(memory);
        }
        var ex = Assert.Throws<InvoiceDataException>(() => ReserveInvoiceWorkbookReader.Read(memory.ToArray()));
        Assert.Equal("INVOICE_WORKBOOK_EMPTY", ex.Code);
    }
}
