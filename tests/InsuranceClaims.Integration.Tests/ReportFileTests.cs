using System.IO.Compression;
using System.Xml.Linq;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Rpt.Api;
using InsuranceClaims.Modules.Rpt.Contracts;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class ReportFileTests
{
    [Fact]
    public async Task PrivateWorkerRendersOnlyLocalSyntheticTables()
    {
        var path = Environment.GetEnvironmentVariable("IC_PDF_WORKER");
        Assert.SkipWhen(string.IsNullOrEmpty(path), "Requires the approved isolated Playwright installation.");
        using var config = new Microsoft.Extensions.Configuration.ConfigurationManager
        {
            ["Reports:Pdf:Worker"] = path,
            ["Reports:Pdf:Sha256"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path!))),
        };
        var renderer = new Host.Providers.PrivatePdf(config);
        var token = TestContext.Current.CancellationToken;
        Assert.Empty(await renderer.RenderAsync("<img src='file:///not-allowed'>", token));
        Assert.Empty(await renderer.RenderAsync("<script src='https://example.invalid'></script>", token));
        foreach (var kind in Enum.GetValues<OperationalReportKind>())
        {
            var rows = ReportFile.Rows(kind, Enumerable.Range(0, kind == OperationalReportKind.Payments ? 1000 : 65)
                .Select(i => new OperationalReportFact
                {
                    Id = Guid.NewGuid(), State = kind switch
                    {
                        OperationalReportKind.Cases => "Open", OperationalReportKind.Assessments => "Active",
                        OperationalReportKind.Referrals => "UnderReview", _ => "Valid",
                    },
                    RecordedAt = DateTimeOffset.UtcNow, ValidAmountRials = 1234567890123456789m,
                    PaymentDate = new DateOnly(2026, 12, 1),
                }).ToArray(), sample: true);
            byte[] result = await renderer.RenderAsync(ReportFile.Html(rows), token);
            Assert.True(result.AsSpan().StartsWith("%PDF-"u8), kind.ToString());
            var pdf = System.Text.Encoding.ASCII.GetString(result);
            Assert.Contains("Vazirmatn", pdf);
            Assert.Contains("/ToUnicode", pdf);
            Assert.True(pdf.Contains("/FontFile") || pdf.Contains("/Type3") && pdf.Contains("/CharProcs"));
        }
    }

    private sealed class ExportGate(string enabled, ReportRelease allowed) : IReportFeatures, IReportReleaseAuthority, IPrivateReportPdf
    {
        public Task<bool> EnabledAsync(string feature, Guid organizationId, CancellationToken token) =>
            Task.FromResult(feature == enabled && organizationId == allowed.OrganizationId);
        public Task<bool> AllowsAsync(ReportRelease release, CancellationToken token) => Task.FromResult(release == allowed);
        public Task<byte[]> RenderAsync(string staticHtml, CancellationToken token) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ExportNeedsBothGatesForTheExactActorFormatAndTemplateAndPrivatePdfRenderer()
    {
        var scope = new OperationalReportScope(OperationalReportAudience.Brokerage, Guid.NewGuid(), null, null, DateTimeOffset.UtcNow);
        var right = new ReportRelease(Guid.NewGuid(), Guid.NewGuid(), OperationalReportKind.Payments, scope,
            PlatformFeatureActions.ExcelReportExport, ReportFile.Template);
        var excel = new ExportGate(right.Feature, right);
        var pdf = new ExportGate(PlatformFeatureActions.PdfReportExport, right with { Feature = PlatformFeatureActions.PdfReportExport });
        Task<bool> Allowed(string format, ExportGate flag, ExportGate? grant, Guid? account = null, IPrivateReportPdf? renderer = null) =>
            OperationalReportEndpoints.AllowsExportAsync(format, account ?? right.AccountId, right.OrganizationId, right.Kind,
                scope, flag, grant, renderer, TestContext.Current.CancellationToken);
        Assert.True(await Allowed("xlsx", excel, excel));
        Assert.False(await Allowed("xlsx", excel, null));
        Assert.False(await Allowed("xlsx", excel, excel, Guid.NewGuid()));
        Assert.False(await Allowed("xlsx", pdf, excel));
        Assert.False(await Allowed("xlsx", excel, pdf));
        Assert.False(await Allowed("xlsx", excel, new ExportGate(right.Feature, right with { Template = "obsolete" })));
        Assert.False(await Allowed("pdf", pdf, pdf));
        Assert.False(await Allowed("pdf", pdf, excel, renderer: pdf));
        Assert.True(await Allowed("pdf", pdf, pdf, renderer: pdf));
        Assert.False(await Allowed("csv", pdf, pdf, renderer: pdf));
    }

    [Theory]
    [InlineData(OperationalReportKind.Cases, "Open")]
    [InlineData(OperationalReportKind.Assessments, "Active")]
    [InlineData(OperationalReportKind.Referrals, "UnderReview")]
    [InlineData(OperationalReportKind.Payments, "Valid")]
    public void SyntheticTemplateUsesOnlyMaskedApprovedFacts(OperationalReportKind kind, string state)
    {
        var facts = Enumerable.Range(1, 65).Select(i => new OperationalReportFact
        {
            Id = Guid.Parse($"99999999-0000-4000-8000-{i:000000000000}"),
            State = state, RecordedAt = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero).AddMinutes(i),
            ValidAmountRials = 1234567890123456789m, PaymentDate = new DateOnly(2026, 11, 30),
        }).ToArray();
        var table = ReportFile.Rows(kind, facts, sample: true);
        var html = ReportFile.Html(table);
        var bytes = ReportFile.Workbook(table);
        Assert.DoesNotContain(facts[0].Id.ToString(), html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("https:", html);
        Assert.Equal(kind == OperationalReportKind.Payments, html.Contains("1234567890123456789"));
        using var archive = new ZipArchive(new MemoryStream(bytes));
        var xml = XDocument.Load(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        XNamespace ns = xml.Root!.Name.Namespace;
        Assert.Equal(67, xml.Descendants(ns + "row").Count());
        using var styles = archive.GetEntry("xl/styles.xml")!.Open();
        Assert.Contains("Vazirmatn", XDocument.Load(styles).ToString());
        Assert.Equal("1", xml.Descendants(ns + "pageSetup").Single().Attribute("fitToWidth")!.Value);
        Assert.All(xml.Descendants(ns + "row").Take(2).Elements(ns + "c"),
            cell => Assert.Equal("1", cell.Attribute("s")!.Value));
        Assert.All(xml.Descendants(ns + "row").Skip(2), row =>
            Assert.Equal("2", row.Elements(ns + "c").First().Attribute("s")!.Value));
        Assert.Equal("1", xml.Descendants(ns + "sheetView").Single().Attribute("rightToLeft")!.Value);
        Assert.All(xml.Descendants(ns + "c"), x => Assert.Equal("inlineStr", x.Attribute("t")!.Value));
        Assert.Empty(xml.Descendants(ns + "f"));
        Assert.DoesNotContain(facts[0].Id.ToString(), xml.ToString());
        Assert.Equal(kind == OperationalReportKind.Payments, xml.ToString().Contains("۱۲۳٬۴۵۶٬۷۸۹٬۰۱۲٬۳۴۵٬۶۷۸٫۹"));
        Assert.True(OperationalReportEndpoints.SameRows(facts, facts.ToArray()));
        Assert.False(OperationalReportEndpoints.SameRows(facts, facts.Skip(1)));
        string? folder = Environment.GetEnvironmentVariable("IC_REPORT_SAMPLES");
        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, $"{kind}-sample.xlsx"), bytes);
            File.WriteAllText(Path.Combine(folder, $"{kind}-sample.html"), html);
        }
    }

    [Fact]
    public void InvalidRowsAreNotTruncatedOrInterpretedAsMarkupOrFormulas()
    {
        OperationalReportFact invalid = new() { State = "=HYPERLINK()", RecordedAt = DateTimeOffset.UtcNow };
        Assert.Throws<ArgumentOutOfRangeException>(() => ReportFile.Rows(OperationalReportKind.Cases,
            Enumerable.Repeat(invalid, 1001).ToArray()));
        Assert.Throws<InvalidOperationException>(() => ReportFile.Rows(OperationalReportKind.Cases, [invalid]));
        Assert.DoesNotContain("<img", ReportFile.Html([["test"], ["<img src=evil>"]]));
        using var zip = new ZipArchive(new MemoryStream(ReportFile.Workbook([["=1+1"]])));
        var xml = XDocument.Load(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        Assert.Contains("=1+1", xml.Root!.Value);
        Assert.DoesNotContain("<f>", xml.ToString());
    }
}
