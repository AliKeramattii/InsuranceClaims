using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Xml;
using InsuranceClaims.Modules.Iam.Contracts;

namespace InsuranceClaims.Modules.Rpt.Api;

internal static class ReportFile
{
    internal const string Template = "StatusDatesMaskedIdValidPayment.v1";
    internal const string WorkbookType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string SheetNs = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    internal static string[][] Rows(OperationalReportKind kind, IReadOnlyList<OperationalReportFact> facts, bool sample = false)
    {
        if (facts.Count > 1000) throw new ArgumentOutOfRangeException(nameof(facts));
        string title = kind switch
        {
            OperationalReportKind.Cases => "پرونده‌ها", OperationalReportKind.Assessments => "ارزیابی مالی",
            OperationalReportKind.Referrals => "ارجاع‌ها", OperationalReportKind.Payments => "پرداخت‌های بیرونی",
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        bool payments = kind == OperationalReportKind.Payments;
        List<string[]> result =
        [
            [sample ? "نمونهٔ ساختگی برای بازبینی" : "گزارش", title],
            payments ? ["پایان شناسه", "وضعیت", "ثبت به وقت جهانی", "تاریخ پرداخت", "مبلغ معتبر (تومان)", "ریال دقیق"]
                : ["پایان شناسه", "وضعیت", "ثبت به وقت جهانی"],
        ];
        var calendar = new PersianCalendar();
        string Date(DateTime value) => Digits(FormattableString.Invariant(
            $"{calendar.GetYear(value):0000}/{calendar.GetMonth(value):00}/{calendar.GetDayOfMonth(value):00}"));
        foreach (var fact in facts)
        {
            var utc = fact.RecordedAt.UtcDateTime;
            List<string> row = ["…" + fact.Id.ToString("N")[^6..], State(fact.State),
                Date(utc) + " " + Digits(utc.ToString("HH:mm", CultureInfo.InvariantCulture))];
            if (payments)
            {
                decimal? valid = fact.State == "Valid" ? fact.ValidAmountRials : null;
                if (valid.HasValue && (valid < 0 || decimal.Truncate(valid.Value) != valid))
                    throw new InvalidOperationException("Invalid payment amount.");
                row.Add(fact.PaymentDate is { } day ? Date(day.ToDateTime(TimeOnly.MinValue)) : "—");
                row.Add(valid.HasValue ? Digits((valid.Value / 10m).ToString("#,##0.#", CultureInfo.InvariantCulture))
                    .Replace(',', '٬').Replace('.', '٫') : "—");
                row.Add(valid?.ToString("0", CultureInfo.InvariantCulture) ?? "—");
            }
            result.Add(row.ToArray());
        }
        return result.ToArray();
    }

    private static string Digits(string value) => string.Concat(value.Select(c => char.IsAsciiDigit(c) ? (char)('۰' + c - '0') : c));

    private static string State(string code) => code switch
    {
        "Draft" => "پیش‌نویس", "Open" => "باز", "DestinationReview" => "بررسی مقصد", "Duplicate" => "تکراری",
        "Cancelled" => "لغو شده", "Closed" => "بسته", "Accepted" => "پذیرفته شده", "Expired" => "منقضی",
        "Revoked" => "پس گرفته شده", "Active" => "فعال", "Submitted" => "ارسال شده", "Completed" => "تکمیل شده",
        "Terminated" => "پایان یافته", "UnderReview" => "در حال بررسی", "RequiresCorrection" => "نیازمند اصلاح",
        "AwaitingReassessment" => "منتظر ارزیابی مجدد", "CorrectableRejection" => "رد قابل اصلاح",
        "FinalRejection" => "رد نهایی", "Valid" => "معتبر", "SuspectedDuplicate" => "مشکوک به تکرار",
        "Discrepancy" => "مغایرت", "Voided" => "باطل شده", _ => throw new InvalidOperationException("Unknown report state."),
    };

    internal static string Html(string[][] rows)
    {
        var html = new StringBuilder("""
            <!doctype html><html lang="fa" dir="rtl"><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none';style-src 'unsafe-inline';font-src data:">
            <style>@page{size:A4 landscape;margin:14mm}body{font:12px Vazirmatn,sans-serif;color:#16324a}
            table{border-collapse:collapse;width:100%}thead{display:table-header-group}tr{break-inside:avoid}
            td,th{text-align:right;padding:7px;border-bottom:1px solid #b2c2cd}th{background:#e5f1ef}
            tr:nth-child(even){background:#f5f8fa}</style><body><h2>
            """);
        html.Append(WebUtility.HtmlEncode(string.Join(" · ", rows[0]))).Append("</h2><table><thead>");
        for (int i = 1; i < rows.Length; i++)
        {
            string tag = i == 1 ? "th" : "td";
            html.Append("<tr>");
            foreach (string cell in rows[i])
                html.Append('<').Append(tag).Append("><bdi>").Append(WebUtility.HtmlEncode(cell)).Append("</bdi></").Append(tag).Append('>');
            html.Append("</tr>");
            if (i == 1) html.Append("</thead><tbody>");
        }
        return html.Append("</tbody></table></body></html>").ToString();
    }

    // Minimal SpreadsheetML. Inline text preserves 19-digit rials and cannot execute formulas or links.
    internal static byte[] Workbook(string[][] rows)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Part(string path, string xml)
            {
                using var stream = zip.CreateEntry(path).Open();
                stream.Write(Encoding.UTF8.GetBytes(xml));
            }
            Part("[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                <Default Extension="xml" ContentType="application/xml"/>
                <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
                <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>
                """);
            Part("_rels/.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """);
            Part("xl/workbook.xml", """
                <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                  xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
                <sheets><sheet name="گزارش" sheetId="1" r:id="rId1"/></sheets></workbook>
                """);
            Part("xl/_rels/workbook.xml.rels", """
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>
                """);
            using var sheet = zip.CreateEntry("xl/worksheets/sheet1.xml").Open();
            using var writer = XmlWriter.Create(sheet, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
            writer.WriteStartElement("worksheet", SheetNs);
            writer.WriteRaw("""
                <sheetViews><sheetView workbookViewId="0" rightToLeft="1"><pane ySplit="2" topLeftCell="A3" state="frozen"/></sheetView></sheetViews>
                <cols><col min="1" max="6" width="29" customWidth="1"/></cols>
                """);
            writer.WriteStartElement("sheetData", SheetNs);
            foreach (var row in rows)
            {
                writer.WriteStartElement("row", SheetNs);
                foreach (var cell in row)
                {
                    writer.WriteStartElement("c", SheetNs);
                    writer.WriteAttributeString("t", "inlineStr");
                    writer.WriteStartElement("is", SheetNs);
                    writer.WriteElementString("t", SheetNs, cell);
                    writer.WriteEndElement();
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
        return buffer.ToArray();
    }
}
