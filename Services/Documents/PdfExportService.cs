using AutoServe.Entities.RepairOrder;
using AutoServe.Services.RepairOrders;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Colors = QuestPDF.Helpers.Colors;
using IContainer = QuestPDF.Infrastructure.IContainer;

namespace AutoServe.Services.Documents;

public interface IPdfExportService
{
    byte[] GenerateJobCardPdf(RepairOrderJobCard jobCard);
}

public sealed class PdfExportService : IPdfExportService
{
    private const string NavyHex = "#0F2942";
    private const string MutedHex = "#64748B";
    private const string LineHex = "#CBD5E1";

    public byte[] GenerateJobCardPdf(RepairOrderJobCard jobCard)
    {
        var ro = jobCard.RepairOrder;
        var customer = ro.Customer;
        var vehicle = ro.Vehicle;
        var branchName = ro.Branch?.Name ?? "Main Branch";
        var branchCode = ro.Branch?.BranchCode ?? "MAIN";
        var statusText = ((RepairOrderStatus)ro.Status).ToString();

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(0);
                page.DefaultTextStyle(x => x.FontSize(9.5f).FontColor(Colors.Grey.Darken4));

                page.Header().Background(NavyHex).PaddingHorizontal(28).PaddingVertical(16).Row(row =>
                {
                    row.RelativeItem().Column(left =>
                    {
                        left.Item().Text("AutoServe Service Center").FontSize(16).Bold().FontColor(Colors.White);
                        left.Item().PaddingTop(2).Text($"AUTOMOTIVE SERVICE CENTER - JOB CARD, {branchName.ToUpperInvariant()}")
                            .FontSize(8).FontColor(Colors.Grey.Lighten2);
                    });
                    row.ConstantItem(170).AlignRight().Column(right =>
                    {
                        right.Item().AlignRight().Text(ro.RoNumber).FontSize(15).Bold().FontColor(Colors.White);
                        right.Item().AlignRight().Text("REPAIR ORDER NUMBER").FontSize(7.5f).Bold().FontColor(Colors.Grey.Lighten2);
                    });
                });

                page.Content().PaddingHorizontal(28).PaddingVertical(16).Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            AddField(left, "RO NUMBER", ro.RoNumber);
                            AddField(left, "BRANCH", $"{branchName} ({branchCode})");
                            AddField(left, "CUSTOMER", $"{jobCard.CustomerName} ({customer?.CustomerNo ?? "N/A"})");
                            AddField(left, "VEHICLE", $"{vehicle?.PlateNumber} - {vehicle?.Make} {vehicle?.Model}".Trim(' ', '-'));
                            AddField(left, "MODEL YEAR", vehicle?.ModelYear.ToString() ?? "N/A");
                            AddField(left, "CHASSIS NO.", vehicle?.ChassisNumber ?? "N/A");
                            AddField(left, "TECHNICIAN", jobCard.TechnicianName);
                            AddField(left, "CREATED BY", ro.CreatedByUser?.FullName ?? "Service Advisor");
                        });

                        row.ConstantItem(24);

                        row.RelativeItem().Column(right =>
                        {
                            AddField(right, "STATUS", statusText);
                            AddField(right, "DATE", ro.CreatedAt.ToLocalTime().ToString("MMM d, yyyy h:mm tt"));
                            AddField(right, "CONTACT", customer?.ContactNumber ?? "N/A");
                            AddField(right, "VEHICLE NO.", vehicle?.VehicleNo ?? "N/A");
                            AddField(right, "COLOR", vehicle?.Color ?? "N/A");
                            AddField(right, "MILEAGE IN", $"{ro.MileageIn:N0} km");
                            AddField(right, "REQUESTED SERVICE", string.IsNullOrWhiteSpace(ro.Complaint) ? "General Inspection" : ro.Complaint);
                            AddField(right, "BRANCH CODE", branchCode);
                        });
                    });

                    col.Item().PaddingVertical(10).LineHorizontal(1).LineColor(LineHex);

                    col.Item().Text("Customer complaint").Bold().FontSize(10);
                    col.Item().PaddingTop(3).PaddingBottom(10).Text(string.IsNullOrWhiteSpace(ro.Complaint) ? "None recorded." : ro.Complaint);

                    AddRuledSection(col, "Diagnosis / findings", 4);
                    AddRuledSection(col, "Services to perform", 4);
                    AddRuledSection(col, "Parts needed (name and quantity)", 4);

                    col.Item().PaddingTop(14).Row(row =>
                    {
                        AddSignatureLine(row.RelativeItem(), "Hours spent");
                        row.ConstantItem(18);
                        AddSignatureLine(row.RelativeItem(), "Date and time of inspection");
                        row.ConstantItem(18);
                        AddSignatureLine(row.RelativeItem(), "Technician signature");
                    });

                    col.Item().PaddingTop(6).Text("The technician records findings, services, parts and hours on this job card before the estimate is prepared.")
                        .FontSize(7.5f).FontColor(MutedHex);
                });

                page.Footer().PaddingHorizontal(28).PaddingBottom(14).Text($"Generated {DateTime.Now:MMM d, yyyy h:mm tt} - {ro.RoNumber}")
                    .FontSize(7.5f).FontColor(MutedHex);
            });
        }).GeneratePdf();
    }

    private static void AddField(ColumnDescriptor col, string label, string value)
    {
        col.Item().PaddingBottom(5).Column(item =>
        {
            item.Item().Text(label).FontSize(7).Bold().FontColor(MutedHex);
            item.Item().Text(string.IsNullOrWhiteSpace(value) ? "N/A" : value).FontSize(9.5f);
        });
    }

    private static void AddRuledSection(ColumnDescriptor col, string title, int lines)
    {
        col.Item().PaddingTop(6).Text(title).Bold().FontSize(10);
        for (var i = 0; i < lines; i++)
        {
            col.Item().PaddingTop(16).LineHorizontal(0.8f).LineColor(LineHex);
        }
        col.Item().PaddingBottom(6);
    }

    private static void AddSignatureLine(IContainer container, string label)
    {
        container.Column(c =>
        {
            c.Item().PaddingBottom(2).Text(label).FontSize(8).FontColor(Colors.Grey.Darken3);
            c.Item().LineHorizontal(1).LineColor(Colors.Grey.Darken2);
        });
    }
}
