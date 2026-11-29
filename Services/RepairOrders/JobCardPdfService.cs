using System.Globalization;
using System.Text;

namespace AutoServe.Services.RepairOrders;

public interface IJobCardPdfService
{
    byte[] Generate(RepairOrderJobCard jobCard);
}

public sealed class JobCardPdfService : IJobCardPdfService
{
    private const float PageWidth = 595f;
    private const float PageHeight = 842f;
    private const float Left = 50f;
    private const float Right = PageWidth - 50f;

    public byte[] Generate(RepairOrderJobCard jobCard)
    {
        ArgumentNullException.ThrowIfNull(jobCard);

        var content = new StringBuilder();
        var repairOrder = jobCard.RepairOrder;

        var y = DrawHeader(content, jobCard);

        y -= 22f;
        y = DrawPair(content, y, "RO number", repairOrder.RoNumber, "Status", jobCard.StatusText);
        y = DrawPair(content, y, "Branch", $"{jobCard.BranchName} ({jobCard.BranchCode})",
            "Date", repairOrder.CreatedAt.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture));
        y = DrawPair(content, y, "Customer", $"{jobCard.CustomerName} ({jobCard.CustomerNo})",
            "Contact", jobCard.CustomerContact);
        y = DrawPair(content, y, "Vehicle", $"{jobCard.PlateNumber} - {jobCard.VehicleDescription}",
            "Vehicle no.", jobCard.VehicleNo);
        y = DrawPair(content, y, "Model year", jobCard.ModelYear > 0
                ? jobCard.ModelYear.ToString(CultureInfo.InvariantCulture)
                : "-",
            "Color", ValueOrDash(jobCard.VehicleColor));
        y = DrawPair(content, y, "Chassis no.", ValueOrDash(jobCard.ChassisNumber),
            "Mileage in", $"{repairOrder.MileageIn:N0} km");
        y = DrawPair(content, y, "Technician", $"{jobCard.TechnicianName} ({jobCard.TechnicianNo})",
            "Requested service", ValueOrDash(repairOrder.RequestedService));
        y = DrawPair(content, y, "Created by", jobCard.CreatedByName, "Branch code", jobCard.BranchCode);

        y -= 8f;
        content.AppendLine($"0.85 0.88 0.92 RG 0.8 w {Left} {F(y)} m {Right} {F(y)} l S");
        y -= 20f;

        y = DrawSectionHeading(content, y, "Customer complaint");
        foreach (var line in Wrap(repairOrder.Complaint, 92, 4))
        {
            DrawText(content, Left, y, 10f, line);
            y -= 14f;
        }

        y -= 8f;
        y = DrawSectionHeading(content, y, "Diagnosis / findings");
        y = DrawRuledLines(content, y, 4);

        y -= 8f;
        y = DrawSectionHeading(content, y, "Services to perform");
        y = DrawRuledLines(content, y, 4);

        y -= 8f;
        y = DrawSectionHeading(content, y, "Parts needed (name and quantity)");
        y = DrawRuledLines(content, y, 4);

        y -= 10f;
        content.AppendLine($"0.85 0.88 0.92 RG 0.8 w {Left} {F(y)} m {Right} {F(y)} l S");
        y -= 22f;
        DrawText(content, Left, y, 8.5f, "Hours spent");
        DrawText(content, 250f, y, 8.5f, "Date and time of inspection");
        DrawText(content, 420f, y, 8.5f, "Technician signature");
        y -= 6f;
        content.AppendLine($"0.2 0.25 0.3 RG 0.8 w {Left} {F(y)} m 210 {F(y)} l S");
        content.AppendLine($"0.2 0.25 0.3 RG 0.8 w 250 {F(y)} m 400 {F(y)} l S");
        content.AppendLine($"0.2 0.25 0.3 RG 0.8 w 420 {F(y)} m {Right} {F(y)} l S");

        y -= 16f;
        content.AppendLine($"0.35 0.42 0.5 rg");
        DrawText(content, Left, y, 8f,
            "The technician records findings, services, parts and hours on this job card before the estimate is prepared.");
        DrawText(content, Left, 30f, 8f,
            $"Generated {DateTime.Now:MMM d, yyyy h:mm tt} - {repairOrder.RoNumber}");

        return BuildPdf(content.ToString());
    }

    private static float DrawHeader(StringBuilder content, RepairOrderJobCard jobCard)
    {
        content.AppendLine("0.05 0.17 0.27 rg");
        content.AppendLine($"0 790 {F(PageWidth)} 52 re f");

        content.AppendLine("1 1 1 rg");
        DrawText(content, Left, 812f, 18f, "AutoServe Service Center", bold: true);
        DrawText(content, Left, 797f, 9f,
            $"AUTOMOTIVE SERVICE CENTER - JOB CARD, {jobCard.BranchName.ToUpperInvariant()}");

        var roNumber = jobCard.RepairOrder.RoNumber;
        DrawText(content, Right - (roNumber.Length * 10.5f), 808f, 17f, roNumber, bold: true);
        DrawText(content, Right - 105f, 795f, 8f, "REPAIR ORDER NUMBER", bold: true);

        return 770f;
    }

    private static float DrawPair(
        StringBuilder content,
        float y,
        string leftLabel,
        string leftValue,
        string rightLabel,
        string rightValue)
    {
        DrawLabelValue(content, Left, y, leftLabel, leftValue, 290f);
        DrawLabelValue(content, 320f, y, rightLabel, rightValue, 225f);
        return y - 22f;
    }

    private static void DrawLabelValue(
        StringBuilder content,
        float x,
        float y,
        string label,
        string value,
        float width)
    {
        content.AppendLine("0.35 0.42 0.5 rg");
        DrawText(content, x, y, 7.5f, label.ToUpperInvariant(), bold: true);

        content.AppendLine("0.08 0.16 0.24 rg");
        var display = string.IsNullOrWhiteSpace(value) ? "-" : value;
        DrawText(content, x, y - 13f, 10.5f, Truncate(display, (int)(width / 5.2f)));
    }

    private static float DrawSectionHeading(StringBuilder content, float y, string text)
    {
        content.AppendLine("0.05 0.17 0.27 rg");
        DrawText(content, Left, y, 11f, text, bold: true);
        return y - 20f;
    }

    private static float DrawRuledLines(StringBuilder content, float y, int count)
    {
        for (var i = 0; i < count; i++)
        {
            content.AppendLine($"0.82 0.86 0.9 RG 0.7 w {Left} {F(y)} m {Right} {F(y)} l S");
            y -= 24f;
        }

        return y;
    }

    private static void DrawText(
        StringBuilder content,
        float x,
        float y,
        float size,
        string text,
        bool bold = false)
    {
        var font = bold ? "/F2" : "/F1";
        content.AppendLine(
            $"BT {font} {F(size)} Tf 1 0 0 1 {F(x)} {F(y)} Tm ({Escape(text)}) Tj ET");
    }

    private static IEnumerable<string> Wrap(string? value, int width, int maxLines)
    {
        var text = string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var current = new StringBuilder();

        foreach (var word in words)
        {
            if (current.Length > 0 && current.Length + word.Length + 1 > width)
            {
                lines.Add(current.ToString());
                current.Clear();

                if (lines.Count == maxLines)
                {
                    return lines;
                }
            }

            if (current.Length > 0)
            {
                current.Append(' ');
            }

            current.Append(word);
        }

        if (current.Length > 0)
        {
            lines.Add(current.ToString());
        }

        return lines.Count == 0 ? new[] { "-" } : lines;
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..Math.Max(0, maxLength - 3)] + "...";

    private static string ValueOrDash(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();

    private static string F(float value) =>
        value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Escape(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            var safe = character is >= ' ' and <= '~' ? character : '?';

            if (safe is '(' or ')' or '\\')
            {
                builder.Append('\\');
            }

            builder.Append(safe);
        }

        return builder.ToString();
    }

    private static byte[] BuildPdf(string content)
    {
        var contentBytes = Encoding.ASCII.GetBytes(content);

        using var output = new MemoryStream();
        var offsets = new List<long> { 0 };

        void Write(string value) => output.Write(Encoding.ASCII.GetBytes(value));

        Write("%PDF-1.4\n");

        offsets.Add(output.Position);
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        offsets.Add(output.Position);
        Write("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");

        offsets.Add(output.Position);
        Write("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] " +
              "/Resources << /Font << /F1 5 0 R /F2 6 0 R >> >> /Contents 4 0 R >>\nendobj\n");

        offsets.Add(output.Position);
        Write($"4 0 obj\n<< /Length {contentBytes.Length} >>\nstream\n");
        output.Write(contentBytes);
        Write("\nendstream\nendobj\n");

        offsets.Add(output.Position);
        Write("5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica " +
              "/Encoding /WinAnsiEncoding >>\nendobj\n");

        offsets.Add(output.Position);
        Write("6 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold " +
              "/Encoding /WinAnsiEncoding >>\nendobj\n");

        var xrefOffset = output.Position;
        Write("xref\n0 7\n");
        Write("0000000000 65535 f \n");

        for (var index = 1; index < offsets.Count; index++)
        {
            Write($"{offsets[index]:D10} 00000 n \n");
        }

        Write($"trailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

        return output.ToArray();
    }
}
