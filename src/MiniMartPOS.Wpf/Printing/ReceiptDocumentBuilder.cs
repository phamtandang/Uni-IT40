using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Wpf.Printing;

public enum ReceiptPaperSize
{
    K80,
    A5
}

public static class ReceiptDocumentBuilder
{
    private static readonly CultureInfo ViCulture = new("vi-VN");

    public static FlowDocument Build(
        OrderDto order,
        StoreInfo store,
        ReceiptPaperSize paperSize,
        QrPaymentMode qrMode,
        int pointsEarned = 0)
    {
        var isK80 = paperSize == ReceiptPaperSize.K80;
        var pageWidth = isK80 ? 302.0 : 559.0; // 80mm / 148mm at 96 DPI
        var baseFont = isK80 ? 10.5 : 12.0;

        var doc = new FlowDocument
        {
            PageWidth = pageWidth,
            ColumnWidth = pageWidth - 24,
            PagePadding = new Thickness(12),
            FontFamily = new FontFamily("Consolas, Segoe UI"),
            FontSize = baseFont,
            Foreground = Brushes.Black,
            Background = Brushes.White
        };

        // Store Header
        var headerPara = new Paragraph { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 6) };
        headerPara.Inlines.Add(new Run($"Loại hình: {store.BusinessType}") { FontSize = baseFont - 1.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.DarkGreen });
        headerPara.Inlines.Add(new LineBreak());
        headerPara.Inlines.Add(new Run(store.Name) { FontWeight = FontWeights.Bold, FontSize = baseFont + 2 });
        headerPara.Inlines.Add(new LineBreak());
        headerPara.Inlines.Add(new Run(store.Address) { FontSize = baseFont - 1.5, Foreground = Brushes.DimGray });
        headerPara.Inlines.Add(new LineBreak());
        headerPara.Inlines.Add(new Run($"Hotline: {store.Hotline}") { FontSize = baseFont - 1.5, Foreground = Brushes.DimGray });
        headerPara.Inlines.Add(new LineBreak());
        headerPara.Inlines.Add(new LineBreak());
        headerPara.Inlines.Add(new Run("HÓA ĐƠN THANH TOÁN") { FontWeight = FontWeights.Bold, FontSize = baseFont + 2 });
        headerPara.Inlines.Add(new LineBreak());
        headerPara.Inlines.Add(new Run("(Phiếu bán hàng máy POS — BM01)") { FontSize = baseFont - 2, Foreground = Brushes.DimGray });
        doc.Blocks.Add(headerPara);

        doc.Blocks.Add(MakeDashedDivider());

        // Metadata
        var metaTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 4) };
        metaTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        metaTable.Columns.Add(new TableColumn { Width = new GridLength(1.6, GridUnitType.Star) });
        var metaGroup = new TableRowGroup();
        AddMetaRow(metaGroup, "Số phiếu:", order.OrderCode, boldValue: true);
        AddMetaRow(metaGroup, "Ngày giờ:", order.CreatedAt);
        AddMetaRow(metaGroup, "Thu ngân:", order.CashierName);
        AddMetaRow(
            metaGroup,
            "Khách hàng:",
            string.IsNullOrWhiteSpace(order.CustomerName)
                ? "Khách lẻ"
                : $"{order.CustomerName} ({order.CustomerPhone})");
        AddMetaRow(metaGroup, "Thanh toán:", FormatPayment(order.PaymentMethod));
        metaTable.RowGroups.Add(metaGroup);
        doc.Blocks.Add(metaTable);

        doc.Blocks.Add(MakeDashedDivider());

        // Items Table
        var itemsTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 4) };
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(2.2, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(0.6, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(1.1, GridUnitType.Star) });
        itemsTable.Columns.Add(new TableColumn { Width = new GridLength(1.2, GridUnitType.Star) });

        var itemsGroup = new TableRowGroup();
        var hdr = new TableRow();
        hdr.Cells.Add(MakeCell("Hàng hóa", TextAlignment.Left, true));
        hdr.Cells.Add(MakeCell("SL", TextAlignment.Center, true));
        hdr.Cells.Add(MakeCell("Đ.Giá", TextAlignment.Right, true));
        hdr.Cells.Add(MakeCell("T.Tiền", TextAlignment.Right, true));
        itemsGroup.Rows.Add(hdr);

        foreach (var item in order.Items)
        {
            var row = new TableRow();
            var unitSuffix = !string.IsNullOrWhiteSpace(item.UnitName) ? $" ({item.UnitName})" : string.Empty;
            row.Cells.Add(MakeCell(item.ProductName + unitSuffix, TextAlignment.Left));
            row.Cells.Add(MakeCell(item.Quantity.ToString("0.###", ViCulture), TextAlignment.Center));
            row.Cells.Add(MakeCell(FormatNumber(item.UnitPrice), TextAlignment.Right));
            row.Cells.Add(MakeCell(FormatNumber(item.LineTotal), TextAlignment.Right, true));
            itemsGroup.Rows.Add(row);
        }

        itemsTable.RowGroups.Add(itemsGroup);
        doc.Blocks.Add(itemsTable);

        doc.Blocks.Add(MakeDashedDivider());

        // Totals
        var totTable = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 4) };
        totTable.Columns.Add(new TableColumn { Width = new GridLength(1.2, GridUnitType.Star) });
        totTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var totGroup = new TableRowGroup();

        AddMetaRow(totGroup, "Tạm tính:", FormatVnd(order.Subtotal), alignRight: true);
        AddMetaRow(totGroup, "Giảm giá:", $"-{FormatVnd(order.DiscountAmount)}", alignRight: true);
        if (order.PointsDiscountAmount > 0)
        {
            AddMetaRow(totGroup, $"Đổi {order.PointsRedeemed} điểm:", $"-{FormatVnd(order.PointsDiscountAmount)}", alignRight: true);
        }
        AddMetaRow(totGroup, "Không gồm thuế GTGT (HKD):", "0 đ", alignRight: true);
        AddMetaRow(totGroup, "TỔNG THANH TOÁN:", FormatVnd(order.TotalAmount), boldValue: true, boldLabel: true, alignRight: true, fontSize: baseFont + 1.5);
        AddMetaRow(totGroup, "Khách trả:", FormatVnd(order.AmountPaid), alignRight: true);
        AddMetaRow(totGroup, "Tiền thừa:", FormatVnd(order.ChangeAmount), alignRight: true);

        if (pointsEarned > 0)
        {
            AddMetaRow(totGroup, "Điểm tích lũy:", $"+{pointsEarned} điểm", boldValue: true, alignRight: true);
        }

        totTable.RowGroups.Add(totGroup);
        doc.Blocks.Add(totTable);

        // QR Block
        if (qrMode != QrPaymentMode.None)
        {
            var payload = QrPayloadBuilder.BuildPayload(qrMode, order.OrderCode, order.TotalAmount, store);
            var qrBitmap = QrImageHelper.GenerateQrBitmap(payload, isK80 ? 5 : 6);
            if (qrBitmap is not null)
            {
                doc.Blocks.Add(MakeDashedDivider());
                var qrTitle = qrMode == QrPaymentMode.Momo
                    ? "QUÉT MÃ QR VÍ MOMO ĐỂ THANH TOÁN"
                    : "QUÉT MÃ VIETQR NGÂN HÀNG";

                var qrHead = new Paragraph(new Run(qrTitle) { FontWeight = FontWeights.Bold, FontSize = baseFont - 0.5 })
                {
                    TextAlignment = TextAlignment.Center,
                    Margin = new Thickness(0, 4, 0, 4)
                };
                doc.Blocks.Add(qrHead);

                var qrImg = new Image
                {
                    Source = qrBitmap,
                    Width = isK80 ? 124 : 148,
                    Height = isK80 ? 124 : 148,
                    Stretch = Stretch.Uniform
                };
                doc.Blocks.Add(new BlockUIContainer(qrImg) { Margin = new Thickness(0, 2, 0, 4) });

                var qrInfo = new Paragraph { TextAlignment = TextAlignment.Center, FontSize = baseFont - 1.5, Margin = new Thickness(0, 2, 0, 4) };
                if (qrMode == QrPaymentMode.Momo)
                {
                    qrInfo.Inlines.Add(new Run($"Ví MoMo: {store.PaymentAccounts.MomoPhone}") { FontWeight = FontWeights.Bold });
                    qrInfo.Inlines.Add(new LineBreak());
                    qrInfo.Inlines.Add(new Run($"Chủ ví: {store.PaymentAccounts.MomoName}"));
                }
                else
                {
                    qrInfo.Inlines.Add(new Run($"{store.PaymentAccounts.BankName} — STK: {store.PaymentAccounts.BankAccount}") { FontWeight = FontWeights.Bold });
                    qrInfo.Inlines.Add(new LineBreak());
                    qrInfo.Inlines.Add(new Run($"Chủ TK: {store.PaymentAccounts.BankAccountName}"));
                }
                qrInfo.Inlines.Add(new LineBreak());
                qrInfo.Inlines.Add(new Run($"Số tiền: {FormatVnd(order.TotalAmount)} | ND: TT {order.OrderCode}") { FontWeight = FontWeights.SemiBold });
                doc.Blocks.Add(qrInfo);
            }
        }

        if (order.Status == OrderStatus.CANCELLED)
        {
            var cancelPara = new Paragraph(new Run("PHIẾU THANH TOÁN ĐÃ HỦY") { FontWeight = FontWeights.Bold, Foreground = Brushes.Crimson })
            {
                TextAlignment = TextAlignment.Center,
                BorderBrush = Brushes.Crimson,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4),
                Margin = new Thickness(0, 6, 0, 6)
            };
            doc.Blocks.Add(cancelPara);
        }

        doc.Blocks.Add(MakeDashedDivider());

        var footer = new Paragraph { TextAlignment = TextAlignment.Center, FontSize = baseFont - 1.5, Foreground = Brushes.DimGray, Margin = new Thickness(0, 4, 0, 0) };
        footer.Inlines.Add(new Run("Phiếu thanh toán bán lẻ — Không gồm thuế GTGT (HKD nộp thuế trực tiếp)"));
        footer.Inlines.Add(new LineBreak());
        footer.Inlines.Add(new Run("Cảm ơn quý khách và hẹn gặp lại!"));
        doc.Blocks.Add(footer);

        return doc;
    }

    private static Paragraph MakeDashedDivider() =>
        new(new Run("----------------------------------------") { Foreground = Brushes.Gray })
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2)
        };

    private static void AddMetaRow(
        TableRowGroup group,
        string label,
        string value,
        bool boldValue = false,
        bool boldLabel = false,
        bool alignRight = true,
        double? fontSize = null)
    {
        var row = new TableRow();
        var c1 = new TableCell(new Paragraph(new Run(label)
        {
            FontWeight = boldLabel ? FontWeights.Bold : FontWeights.Normal
        }) { Margin = new Thickness(0, 1, 0, 1) });
        var c2 = new TableCell(new Paragraph(new Run(value)
        {
            FontWeight = boldValue ? FontWeights.Bold : FontWeights.Normal
        })
        {
            TextAlignment = alignRight ? TextAlignment.Right : TextAlignment.Left,
            Margin = new Thickness(0, 1, 0, 1)
        });
        if (fontSize.HasValue)
        {
            c1.FontSize = fontSize.Value;
            c2.FontSize = fontSize.Value;
        }
        row.Cells.Add(c1);
        row.Cells.Add(c2);
        group.Rows.Add(row);
    }

    private static TableCell MakeCell(string text, TextAlignment align, bool bold = false) =>
        new(new Paragraph(new Run(text) { FontWeight = bold ? FontWeights.Bold : FontWeights.Normal })
        {
            TextAlignment = align,
            Margin = new Thickness(0, 2, 0, 2)
        });

    private static string FormatNumber(decimal v) =>
        string.Format(ViCulture, "{0:N0}", Math.Round(v, MidpointRounding.AwayFromZero));

    private static string FormatVnd(decimal v) => $"{FormatNumber(v)} đ";

    private static string FormatPayment(PaymentMethod m) => m switch
    {
        PaymentMethod.CASH => "Tiền mặt",
        PaymentMethod.TRANSFER => "VietQR Ngân hàng",
        PaymentMethod.MOMO => "Ví MoMo",
        PaymentMethod.CARD => "Thẻ ATM/POS",
        _ => m.ToString()
    };
}
