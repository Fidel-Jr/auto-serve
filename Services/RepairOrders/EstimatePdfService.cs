using System.Globalization;
using System.Text;
using AutoServe.Entities.RepairOrder;

namespace AutoServe.Services.RepairOrders;

public interface IEstimatePdfService
{
    byte[] Generate(EstimateContext context);
}

public sealed class EstimatePdfService : IEstimatePdfService
{
    private const float PageWidth = 595f;
    private const float PageHeight = 842f;
    private const float Left = 50f;
    private const float Right = PageWidth - 50f;

    public byte[] Generate(EstimateContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var estimate = context.Estimate
            ?? throw new InvalidOperationException("There is no estimate to print.");
        var jobCard = context.JobCard;
        var repairOrder = jobCard.RepairOrder;

        var content = new StringBuilder();

        content.AppendLine("0.05 0.17 0.27 rg");
        content.AppendLine($"0 790 {F(PageWidth)} 52 re f");
        content.AppendLine("0.95 0.40 0.06 rg");
        content.AppendLine($"0 790 {F(PageWidth)} 4 re f");

        content.AppendLine("1 1 1 rg");
        DrawText(content, Left, 812f, 18f, "AutoServe Service Center", bold: true);
        DrawText(content, Left, 797f, 9f,
            $"AUTOMOTIVE SERVICE CENTER - ESTIMATE, {jobCard.BranchName.ToUpperInvariant()}");

        DrawRightText(content, Right, 812f, 17f, estimate.EstimateNo, bold: true);
        DrawRightText(content, Right, 797f, 8f, $"VERSION {estimate.VersionNo} - {estimate.Status.ToEstimateStatusText().ToUpperInvariant()}");

        var y = 770f;
        y = DrawPair(content, y, "Repair order", repairOrder.RoNumber,
            "Estimate date", estimate.CreatedAt.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture));
        y = DrawPair(content, y, "Customer", $"{jobCard.CustomerName} ({jobCard.CustomerNo})",
            "Contact", jobCard.CustomerContact);
        y = DrawPair(content, y, "Vehicle", $"{jobCard.PlateNumber} - {jobCard.VehicleDescription}",
            "Vehicle no.", jobCard.VehicleNo);
        y = DrawPair(content, y, "Technician", jobCard.TechnicianName,
            "Branch", $"{jobCard.BranchName} ({jobCard.BranchCode})");
        if (!string.IsNullOrWhiteSpace(estimate.RevisionReason))
        {
            y = DrawPair(content, y, "Revision reason", estimate.RevisionReason,
                "Prepared by", estimate.PreparedByUser?.FullName ?? jobCard.CreatedByName);
        }

        y -= 6f;
        content.AppendLine($"0.85 0.88 0.92 RG 0.8 w {Left} {F(y)} m {Right} {F(y)} l S");
        y -= 24f;

        DrawText(content, Left, y, 8f, "DESCRIPTION", bold: true);
        DrawRightText(content, 330f, y, 8f, "QTY / HRS", bold: true);
        DrawRightText(content, 425f, y, 8f, "RATE", bold: true);
        DrawRightText(content, Right, y, 8f, "AMOUNT", bold: true);
        y -= 6f;
        content.AppendLine($"0.05 0.17 0.27 RG 0.8 w {Left} {F(y)} m {Right} {F(y)} l S");
        y -= 18f;

        var shown = 0;
        foreach (var line in context.LaborLines)
        {
            if (shown++ >= 22) break;
            y = DrawLine(content, y, line, "Labor");
        }

        foreach (var line in context.PartLines)
        {
            if (shown++ >= 22) break;
            y = DrawLine(content, y, line, "Part");
        }

        var remaining = context.LaborLines.Count + context.PartLines.Count - shown;
        if (remaining > 0)
        {
            DrawText(content, Left, y, 8.5f, $"...and {remaining} more line(s).", bold: false);
            y -= 18f;
        }

        if (context.LaborLines.Count + context.PartLines.Count == 0)
        {
            DrawText(content, Left, y, 9.5f, "No priced lines.");
            y -= 18f;
        }

        y -= 4f;
        content.AppendLine($"0.85 0.88 0.92 RG 0.8 w {Left} {F(y)} m {Right} {F(y)} l S");
        y -= 20f;

        var subtotal = estimate.LaborSubtotal + estimate.PartsSubtotal;
        y = DrawTotal(content, y, "Labor subtotal", estimate.LaborSubtotal);
        y = DrawTotal(content, y, "Parts subtotal", estimate.PartsSubtotal);
        y = DrawTotal(content, y, "Subtotal", subtotal);
        y = DrawTotal(content, y, "Discount", -estimate.DiscountAmount);
        y = DrawTotal(content, y, $"VAT ({estimate.VatRate:0.##}%)", estimate.VatAmount);

        y -= 4f;
        content.AppendLine($"0.05 0.17 0.27 RG 1 w {380} {F(y)} m {Right} {F(y)} l S");
        y -= 20f;
        content.AppendLine("0.05 0.17 0.27 rg");
        DrawText(content, 382f, y, 11f, "TOTAL", bold: true);
        DrawRightText(content, Right, y, 12f, Amount(estimate.TotalAmount), bold: true);

        y -= 30f;
        if (!string.IsNullOrWhiteSpace(estimate.Notes))
        {
            DrawText(content, Left, y, 9f, "Notes", bold: true);
            y -= 13f;
            foreach (var line in Wrap(estimate.Notes, 96, 3))
            {
                DrawText(content, Left, y, 9f, line);
                y -= 12f;
            }
        }

        y = Math.Max(y, 150f);
        content.AppendLine("0.35 0.42 0.5 rg");
        //DrawText(content, Left, y, 8f,
        //    "This estimate is valid for 30 days. Prices are frozen once the estimate is sent.");
        //DrawText(content, Left, y - 12f, 8f,
        //    "Additional work discovered after sending creates a new estimate version.");

        var signY = 90f;
        content.AppendLine($"0.2 0.25 0.3 RG 0.8 w {Left} {F(signY)} m 240 {F(signY)} l S");
        content.AppendLine($"0.2 0.25 0.3 RG 0.8 w 310 {F(signY)} m {Right} {F(signY)} l S");
        content.AppendLine("0.35 0.42 0.5 rg");
        DrawText(content, Left, signY - 12f, 8f, "Customer / authorized representative");
        DrawText(content, 310f, signY - 12f, 8f, "Date approved or declined");

        DrawText(content, Left, 30f, 8f,
            $"Generated {DateTime.Now:MMM d, yyyy h:mm tt} - {estimate.EstimateNo}");

        return BuildPdf(content.ToString());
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
        DrawText(content, x, y - 13f, 10f, Truncate(string.IsNullOrWhiteSpace(value) ? "-" : value, (int)(width / 5.2f)));
    }

    private static float DrawLine(StringBuilder content, float y, EstimateLineView line, string kind)
    {
        var description = $"[{kind}] {line.Description}";
        if (line.NeedsPricing)
        {
            description += " - NEEDS PRICING";
        }

        content.AppendLine("0.08 0.16 0.24 rg");
        DrawText(content, Left, y, 9f, Truncate(description, 58));

        var quantity = line.IsLabor ? line.Quantity.ToString("0.##", CultureInfo.InvariantCulture)
            : line.Quantity.ToString("0", CultureInfo.InvariantCulture);
        DrawRightText(content, 330f, y, 9f, quantity);
        DrawRightText(content, 425f, y, 9f,
            line.UnitPrice is null ? "-" : line.UnitPrice.Value.ToString("N2", CultureInfo.InvariantCulture));
        DrawRightText(content, Right, y, 9f,
            line.LineTotal is null ? "-" : line.LineTotal.Value.ToString("N2", CultureInfo.InvariantCulture));

        return y - 16f;
    }

    private static float DrawTotal(StringBuilder content, float y, string label, decimal amount)
    {
        content.AppendLine("0.35 0.42 0.5 rg");
        DrawRightText(content, 470f, y, 9f, label);
        content.AppendLine("0.08 0.16 0.24 rg");
        DrawRightText(content, Right, y, 9f, Amount(amount));
        return y - 15f;
    }

    private static string Amount(decimal value) =>
        value < 0
            ? $"-PHP {Math.Abs(value).ToString("N2", CultureInfo.InvariantCulture)}"
            : $"PHP {value.ToString("N2", CultureInfo.InvariantCulture)}";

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

    private static void DrawRightText(
        StringBuilder content,
        float rightX,
        float y,
        float size,
        string text,
        bool bold = false)
    {
        var width = text.Length * size * 0.5f;
        DrawText(content, rightX - width, y, size, text, bold);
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
