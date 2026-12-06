using System.Globalization;
using System.Net;
using System.Text;
using MiniMartPOS.Core.Config;
using MiniMartPOS.Core.DTOs;
using MiniMartPOS.Core.Entities;

namespace MiniMartPOS.Core.Export;

public static class DocumentExportHelper
{
    private static readonly CultureInfo ViCulture = new("vi-VN");

    // --- BM02: ĐƠN ĐẶT / ĐỀ NGHỊ NHẬP HÀNG ---
    public static string ExportPurchaseOrderHtml(PurchaseOrderDto po, StoreInfo? store = null)
    {
        var info = store ?? StoreConfig.Default;
        var rows = new StringBuilder();
        var stt = 1;
        foreach (var item in po.Items)
        {
            rows.AppendLine($"<tr><td class='c'>{stt++}</td><td>{E(item.Sku)}</td><td>{E(item.ProductName)}</td><td class='c'>{E(item.Unit)}</td><td class='r'>{FmtQty(item.OrderedQty)}</td><td class='r'>{FmtVnd(item.EstimatedUnitCost)}</td><td class='r b'>{FmtVnd(item.LineTotal)}</td></tr>");
        }

        var meta = $"""
            <div><strong>Số đơn đặt:</strong> {E(po.OrderCode)}</div>
            <div><strong>Ngày lập:</strong> {E(po.CreatedAt)}</div>
            <div><strong>Nhà cung cấp:</strong> {E(po.SupplierName)}</div>
            <div><strong>Ngày giao dự kiến:</strong> {E(po.ExpectedDeliveryDate ?? "—")}</div>
            <div><strong>Người đề nghị:</strong> {E(po.CreatedByName)}</div>
            <div><strong>Trạng thái:</strong> {E(FormatPoStatus(po.Status))}</div>
            <div style='grid-column:span 2'><strong>Ghi chú:</strong> {E(string.IsNullOrWhiteSpace(po.Note) ? "—" : po.Note)}</div>
            """;

        var table = $"""
            <table>
              <thead>
                <tr><th>STT</th><th>Mã SKU</th><th>Tên hàng hóa</th><th>ĐVT</th><th>SL đặt</th><th>Đơn giá dự kiến</th><th>Thành tiền</th></tr>
              </thead>
              <tbody>
                {rows}
              </tbody>
              <tfoot>
                <tr><td colspan='6' class='r b'>TỔNG GIÁ TRỊ DỰ KIẾN</td><td class='r b'>{FmtVnd(po.TotalEstimatedAmount)}</td></tr>
              </tfoot>
            </table>
            """;

        return BuildHtmlShell(
            info,
            "BIỂU MẪU BM02 — ĐƠN ĐẶT / ĐỀ NGHỊ NHẬP HÀNG",
            po.OrderCode,
            meta,
            table,
            ("Người đề nghị (Thủ kho)", "Chủ hộ / Quản lý duyệt", "Xác nhận Nhà cung cấp"));
    }

    public static string ExportPurchaseOrderCsv(PurchaseOrderDto po)
    {
        var sb = new StringBuilder();
        sb.AppendLine("OrderCode,SupplierName,Status,ExpectedDeliveryDate,CreatedAt,Sku,ProductName,Unit,OrderedQty,EstimatedUnitCost,LineTotal");
        foreach (var item in po.Items)
        {
            sb.AppendLine(string.Join(",",
                Csv(po.OrderCode),
                Csv(po.SupplierName),
                Csv(po.Status.ToString()),
                Csv(po.ExpectedDeliveryDate ?? ""),
                Csv(po.CreatedAt),
                Csv(item.Sku),
                Csv(item.ProductName),
                Csv(item.Unit),
                item.OrderedQty.ToString("0.###", CultureInfo.InvariantCulture),
                ((long)Math.Round(item.EstimatedUnitCost)).ToString(CultureInfo.InvariantCulture),
                ((long)Math.Round(item.LineTotal)).ToString(CultureInfo.InvariantCulture)));
        }
        return sb.ToString();
    }

    // --- BM03: PHIẾU NHẬP HÀNG ---
    public static string ExportStockReceiptHtml(StockReceiptDto receipt, StoreInfo? store = null)
    {
        var info = store ?? StoreConfig.Default;
        var rows = new StringBuilder();
        var stt = 1;
        foreach (var item in receipt.Items)
        {
            var batchInfo = string.IsNullOrWhiteSpace(item.BatchCode) ? "—" : item.BatchCode;
            var hsdInfo = item.ExpiryDate.HasValue ? item.ExpiryDate.Value.ToString("yyyy-MM-dd") : "—";
            rows.AppendLine($"<tr><td class='c'>{stt++}</td><td>{E(item.Sku)}</td><td>{E(item.ProductName)}</td><td class='c'>{E(item.Unit)}</td><td class='c'>{E(batchInfo)}<br/><small>{E(hsdInfo)}</small></td><td class='r'>{FmtQty(item.Quantity)}</td><td class='r'>{FmtVnd(item.UnitCost)}</td><td class='r b'>{FmtVnd(item.LineTotal)}</td></tr>");
        }

        var meta = $"""
            <div><strong>Số phiếu nhập:</strong> {E(receipt.ReceiptCode)}</div>
            <div><strong>Ngày giờ nhập:</strong> {E(receipt.CreatedAt)}</div>
            <div><strong>Nhà cung cấp:</strong> {E(receipt.SupplierName)}</div>
            <div><strong>Đơn đặt tham chiếu (BM02):</strong> {E(receipt.PurchaseOrderCode ?? "Nhập trực tiếp")}</div>
            <div><strong>Người lập phiếu:</strong> {E(receipt.CreatedByName)}</div>
            <div><strong>Ghi chú:</strong> {E(string.IsNullOrWhiteSpace(receipt.Note) ? "—" : receipt.Note)}</div>
            """;

        var table = $"""
            <table>
              <thead>
                <tr><th>STT</th><th>Mã SKU</th><th>Tên hàng hóa</th><th>ĐVT</th><th>Số lô / HSD</th><th>SL thực nhập</th><th>Đơn giá nhập</th><th>Thành tiền</th></tr>
              </thead>
              <tbody>
                {rows}
              </tbody>
              <tfoot>
                <tr><td colspan='7' class='r b'>TỔNG GIÁ TRỊ NHẬP KHO</td><td class='r b'>{FmtVnd(receipt.TotalCost)}</td></tr>
              </tfoot>
            </table>
            """;

        return BuildHtmlShell(
            info,
            "BIỂU MẪU BM03 — PHIẾU NHẬP HÀNG (NHẬP KHO)",
            receipt.ReceiptCode,
            meta,
            table,
            ("Người lập phiếu (Thủ kho)", "Người giao hàng (NCC)", "Chủ hộ / Quản lý xác nhận"));
    }

    public static string ExportStockReceiptCsv(StockReceiptDto receipt)
    {
        var sb = new StringBuilder();
        sb.AppendLine("ReceiptCode,PurchaseOrderCode,SupplierName,CreatedAt,Sku,ProductName,Unit,BatchCode,ExpiryDate,Quantity,UnitCost,LineTotal");
        foreach (var item in receipt.Items)
        {
            sb.AppendLine(string.Join(",",
                Csv(receipt.ReceiptCode),
                Csv(receipt.PurchaseOrderCode ?? ""),
                Csv(receipt.SupplierName),
                Csv(receipt.CreatedAt),
                Csv(item.Sku),
                Csv(item.ProductName),
                Csv(item.Unit),
                Csv(item.BatchCode ?? ""),
                Csv(item.ExpiryDate?.ToString("yyyy-MM-dd") ?? ""),
                item.Quantity.ToString("0.###", CultureInfo.InvariantCulture),
                ((long)Math.Round(item.UnitCost)).ToString(CultureInfo.InvariantCulture),
                ((long)Math.Round(item.LineTotal)).ToString(CultureInfo.InvariantCulture)));
        }
        return sb.ToString();
    }

    // --- BM04: PHIẾU KIỂM KHO ---
    public static string ExportStockCheckHtml(StockCheckDto check, StoreInfo? store = null)
    {
        var info = store ?? StoreConfig.Default;
        var rows = new StringBuilder();
        var stt = 1;
        foreach (var item in check.Items)
        {
            var diffText = item.DiffQty > 0 ? $"+{FmtQty(item.DiffQty)}" : FmtQty(item.DiffQty);
            rows.AppendLine($"<tr><td class='c'>{stt++}</td><td>{E(item.Sku)}</td><td>{E(item.ProductName)}</td><td class='c'>{E(item.Unit)}</td><td class='r'>{FmtQty(item.SystemQty)}</td><td class='r'>{FmtQty(item.ActualQty)}</td><td class='r b'>{E(diffText)}</td><td>{E(string.IsNullOrWhiteSpace(item.Reason) ? "—" : item.Reason)}</td></tr>");
        }

        var meta = $"""
            <div><strong>Số phiếu kiểm:</strong> {E(check.CheckCode)}</div>
            <div><strong>Ngày giờ kiểm:</strong> {E(check.CreatedAt)}</div>
            <div><strong>Người duyệt cân bằng:</strong> {E(check.CreatedByName)}</div>
            <div><strong>Trạng thái:</strong> Đã cân bằng tồn kho thực tế</div>
            <div style='grid-column:span 2'><strong>Ghi chú:</strong> {E(string.IsNullOrWhiteSpace(check.Note) ? "—" : check.Note)}</div>
            """;

        var table = $"""
            <table>
              <thead>
                <tr><th>STT</th><th>Mã SKU</th><th>Tên hàng hóa</th><th>ĐVT</th><th>Tồn sổ sách</th><th>Tồn thực tế</th><th>Chênh lệch</th><th>Lý do chênh lệch</th></tr>
              </thead>
              <tbody>
                {rows}
              </tbody>
            </table>
            """;

        return BuildHtmlShell(
            info,
            "BIỂU MẪU BM04 — PHIẾU KIỂM KHO HÀNG HÓA",
            check.CheckCode,
            meta,
            table,
            ("Thủ kho kiểm kê", "Thu ngân đối chiếu", "Chủ hộ / Quản lý duyệt cân bằng"));
    }

    public static string ExportStockCheckCsv(StockCheckDto check)
    {
        var sb = new StringBuilder();
        sb.AppendLine("CheckCode,CreatedBy,CreatedAt,Sku,ProductName,Unit,SystemQty,ActualQty,DiffQty,Reason");
        foreach (var item in check.Items)
        {
            sb.AppendLine(string.Join(",",
                Csv(check.CheckCode),
                Csv(check.CreatedByName),
                Csv(check.CreatedAt),
                Csv(item.Sku),
                Csv(item.ProductName),
                Csv(item.Unit),
                item.SystemQty.ToString("0.###", CultureInfo.InvariantCulture),
                item.ActualQty.ToString("0.###", CultureInfo.InvariantCulture),
                item.DiffQty.ToString("0.###", CultureInfo.InvariantCulture),
                Csv(item.Reason)));
        }
        return sb.ToString();
    }

    // --- BM05: PHIẾU XUẤT HÀNG ---
    public static string ExportStockIssueHtml(StockIssueDto issue, StoreInfo? store = null)
    {
        var info = store ?? StoreConfig.Default;
        var rows = new StringBuilder();
        var stt = 1;
        foreach (var item in issue.Items)
        {
            rows.AppendLine($"<tr><td class='c'>{stt++}</td><td>{E(item.Sku)}</td><td>{E(item.ProductName)}</td><td class='c'>{E(item.Unit)}</td><td class='r'>{FmtQty(item.Quantity)}</td><td class='r'>{FmtVnd(item.UnitCost)}</td><td class='r b'>{FmtVnd(item.LineTotal)}</td><td>{E(string.IsNullOrWhiteSpace(item.Reason) ? "—" : item.Reason)}</td></tr>");
        }

        var meta = $"""
            <div><strong>Số phiếu xuất:</strong> {E(issue.IssueCode)}</div>
            <div><strong>Ngày giờ xuất:</strong> {E(issue.CreatedAt)}</div>
            <div><strong>Loại xuất kho:</strong> {E(FormatIssueType(issue.IssueType))}</div>
            <div><strong>Nhà cung cấp (nếu trả NCC):</strong> {E(issue.SupplierName ?? "—")}</div>
            <div><strong>Người lập phiếu:</strong> {E(issue.CreatedByName)}</div>
            <div><strong>Ghi chú:</strong> {E(string.IsNullOrWhiteSpace(issue.Note) ? "—" : issue.Note)}</div>
            """;

        var table = $"""
            <table>
              <thead>
                <tr><th>STT</th><th>Mã SKU</th><th>Tên hàng hóa</th><th>ĐVT</th><th>SL xuất</th><th>Đơn giá vốn</th><th>Thành tiền vốn</th><th>Lý do cụ thể</th></tr>
              </thead>
              <tbody>
                {rows}
              </tbody>
              <tfoot>
                <tr><td colspan='6' class='r b'>TỔNG GIÁ TRỊ VỐN XUẤT KHO</td><td class='r b'>{FmtVnd(issue.TotalCost)}</td><td></td></tr>
              </tfoot>
            </table>
            """;

        return BuildHtmlShell(
            info,
            "BIỂU MẪU BM05 — PHIẾU XUẤT HÀNG (NGOÀI BÁN LẺ POS)",
            issue.IssueCode,
            meta,
            table,
            ("Người lập phiếu (Thủ kho)", "Người nhận / Chứng kiến", "Chủ hộ / Quản lý duyệt xuất"));
    }

    public static string ExportStockIssueCsv(StockIssueDto issue)
    {
        var sb = new StringBuilder();
        sb.AppendLine("IssueCode,IssueType,SupplierName,CreatedAt,Sku,ProductName,Unit,Quantity,UnitCost,LineTotal,Reason");
        foreach (var item in issue.Items)
        {
            sb.AppendLine(string.Join(",",
                Csv(issue.IssueCode),
                Csv(issue.IssueType.ToString()),
                Csv(issue.SupplierName ?? ""),
                Csv(issue.CreatedAt),
                Csv(item.Sku),
                Csv(item.ProductName),
                Csv(item.Unit),
                item.Quantity.ToString("0.###", CultureInfo.InvariantCulture),
                ((long)Math.Round(item.UnitCost)).ToString(CultureInfo.InvariantCulture),
                ((long)Math.Round(item.LineTotal)).ToString(CultureInfo.InvariantCulture),
                Csv(item.Reason ?? "")));
        }
        return sb.ToString();
    }

    // --- MẪU S1-HKD: SỔ CHI TIẾT DOANH THU BÁN HÀNG HÓA, DỊCH VỤ (THÔNG TƯ 88/2021/TT-BTC) ---
    public static string ExportHkdRevenueBookHtml(
        IReadOnlyList<OrderDto> orders,
        IReadOnlyList<OrderReturnDto> returns,
        DateTime? fromDate = null,
        DateTime? toDate = null,
        StoreInfo? store = null)
    {
        var info = store ?? StoreConfig.Default;
        var entries = BuildS1HkdEntries(orders, returns);
        var rows = new StringBuilder();
        var stt = 1;
        decimal sumGross = 0m;
        decimal sumDeduction = 0m;
        decimal sumNet = 0m;

        foreach (var e in entries)
        {
            sumGross += e.GrossRevenue;
            sumDeduction += e.Deduction;
            sumNet += e.NetRevenue;
            rows.AppendLine($"<tr><td class='c'>{stt++}</td><td class='c'>{E(e.RecordDate)}</td><td class='c'>{E(e.VoucherCode)}</td><td>{E(e.Description)}</td><td class='r'>{FmtVnd(e.GrossRevenue)}</td><td class='r'>{FmtVnd(e.Deduction)}</td><td class='r b'>{FmtVnd(e.NetRevenue)}</td><td>{E(e.Note)}</td></tr>");
        }

        var periodText = (fromDate, toDate) switch
        {
            (null, null) => "Toàn kỳ hoạt động",
            (DateTime f, null) => $"Từ ngày {f:dd/MM/yyyy}",
            (null, DateTime t) => $"Đến ngày {t:dd/MM/yyyy}",
            (DateTime f, DateTime t) => $"Từ ngày {f:dd/MM/yyyy} đến ngày {t:dd/MM/yyyy}"
        };

        var meta = $"""
            <div><strong>Mẫu biểu:</strong> Mẫu số S1-HKD (Ban hành kèm theo Thông tư số 88/2021/TT-BTC ngày 11/10/2021)</div>
            <div><strong>Kỳ ghi sổ:</strong> {E(periodText)}</div>
            <div><strong>Ngành nghề:</strong> Phân phối, cung cấp hàng hóa bán lẻ (thuế GTGT 1% · thuế TNCN 0,5% trực tiếp trên doanh thu)</div>
            <div><strong>Ngày xuất sổ:</strong> {E(VietnamClock.NowTimestamp)}</div>
            """;

        var table = $"""
            <table>
              <thead>
                <tr>
                  <th>STT</th>
                  <th>Ngày ghi sổ</th>
                  <th>Số hiệu CT</th>
                  <th>Diễn giải nghiệp vụ</th>
                  <th>Doanh thu bán hàng</th>
                  <th>Giảm trừ / Trả lại</th>
                  <th>Doanh thu thuần</th>
                  <th>Ghi chú</th>
                </tr>
              </thead>
              <tbody>
                {rows}
              </tbody>
              <tfoot>
                <tr>
                  <td colspan='4' class='r b'>CỘNG PHÁT SINH TRONG KỲ</td>
                  <td class='r b'>{FmtVnd(sumGross)}</td>
                  <td class='r b'>{FmtVnd(sumDeduction)}</td>
                  <td class='r b'>{FmtVnd(sumNet)}</td>
                  <td></td>
                </tr>
              </tfoot>
            </table>
            """;

        return BuildHtmlShell(
            info,
            "SỔ CHI TIẾT DOANH THU BÁN HÀNG HÓA, DỊCH VỤ (MẪU S1-HKD — TT 88/2021/TT-BTC)",
            $"S1-HKD-{VietnamClock.TodayCodePart}",
            meta,
            table,
            ("Người lập sổ", "Kế toán / Thu ngân đối chiếu", "Người đại diện Hộ kinh doanh"));
    }

    public static string ExportHkdRevenueBookCsv(
        IReadOnlyList<OrderDto> orders,
        IReadOnlyList<OrderReturnDto> returns)
    {
        var entries = BuildS1HkdEntries(orders, returns);
        var sb = new StringBuilder();
        sb.AppendLine("RecordDate,VoucherCode,Description,GrossRevenue,Deduction,NetRevenue,Note");
        foreach (var e in entries)
        {
            sb.AppendLine(string.Join(",",
                Csv(e.RecordDate),
                Csv(e.VoucherCode),
                Csv(e.Description),
                ((long)Math.Round(e.GrossRevenue)).ToString(CultureInfo.InvariantCulture),
                ((long)Math.Round(e.Deduction)).ToString(CultureInfo.InvariantCulture),
                ((long)Math.Round(e.NetRevenue)).ToString(CultureInfo.InvariantCulture),
                Csv(e.Note)));
        }
        return sb.ToString();
    }

    private sealed record S1HkdEntry(
        string SortKey,
        string RecordDate,
        string VoucherCode,
        string Description,
        decimal GrossRevenue,
        decimal Deduction,
        decimal NetRevenue,
        string Note);

    private static List<S1HkdEntry> BuildS1HkdEntries(
        IReadOnlyList<OrderDto> orders,
        IReadOnlyList<OrderReturnDto> returns)
    {
        var entries = new List<S1HkdEntry>();

        foreach (var o in orders.Where(x => x.Status == OrderStatus.COMPLETED))
        {
            var dateOnly = o.CreatedAt.Length >= 10 ? o.CreatedAt[..10] : o.CreatedAt;
            var totalDisc = o.DiscountAmount + o.PointsDiscountAmount;
            entries.Add(new S1HkdEntry(
                SortKey: o.CreatedAt,
                RecordDate: dateOnly,
                VoucherCode: o.OrderCode,
                Description: $"Bán lẻ hàng hóa ({o.PaymentMethod}) — {o.CashierName}",
                GrossRevenue: o.Subtotal,
                Deduction: totalDisc,
                NetRevenue: o.TotalAmount,
                Note: string.IsNullOrWhiteSpace(o.Note) ? "BM01" : o.Note));
        }

        foreach (var r in returns)
        {
            var dateOnly = r.CreatedAt.Length >= 10 ? r.CreatedAt[..10] : r.CreatedAt;
            entries.Add(new S1HkdEntry(
                SortKey: r.CreatedAt,
                RecordDate: dateOnly,
                VoucherCode: r.ReturnCode,
                Description: $"Khách trả hàng một phần đơn {r.OrderCode} ({r.RefundMethod})",
                GrossRevenue: 0m,
                Deduction: r.RefundAmount,
                NetRevenue: -r.RefundAmount,
                Note: string.IsNullOrWhiteSpace(r.Reason) ? "Trả hàng" : r.Reason));
        }

        return entries.OrderBy(e => e.SortKey, StringComparer.Ordinal).ToList();
    }

    private static string BuildHtmlShell(
        StoreInfo store,
        string docTitle,
        string docCode,
        string metaGridHtml,
        string tableHtml,
        (string Sig1, string Sig2, string Sig3) signatures) =>
        $$"""
        <!DOCTYPE html>
        <html lang="vi">
        <head>
          <meta charset="utf-8" />
          <title>{{E(docTitle)}} — {{E(docCode)}}</title>
          <style>
            body { font-family: 'Segoe UI', Arial, sans-serif; color: #0f172a; margin: 24px auto; max-width: 920px; font-size: 13px; }
            .store-hdr { border-bottom: 2px solid #0f172a; padding-bottom: 10px; margin-bottom: 16px; display: flex; justify-content: space-between; align-items: flex-start; }
            .store-name { font-size: 16px; font-weight: 700; text-transform: uppercase; }
            .store-sub { font-size: 12px; color: #475569; margin-top: 2px; }
            .doc-title { text-align: center; font-size: 17px; font-weight: 700; margin: 14px 0 4px; color: #0f172a; }
            .doc-sub { text-align: center; font-size: 12px; color: #475569; margin-bottom: 14px; }
            .meta { display: grid; grid-template-columns: 1fr 1fr; gap: 6px 18px; background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 6px; padding: 12px 14px; margin-bottom: 16px; }
            table { width: 100%; border-collapse: collapse; margin-bottom: 20px; }
            th, td { border: 1px solid #cbd5e1; padding: 7px 8px; }
            th { background: #e2e8f0; text-align: center; font-weight: 700; }
            tfoot td { background: #f1f5f9; }
            .c { text-align: center; }
            .r { text-align: right; }
            .b { font-weight: 700; }
            .sigs { display: grid; grid-template-columns: repeat(3, 1fr); gap: 16px; text-align: center; margin-top: 28px; }
            .sig-box { padding-bottom: 58px; }
            .sig-title { font-weight: 700; }
            .sig-note { font-size: 11px; color: #64748b; font-style: italic; }
            @media print { body { margin: 0; max-width: none; } }
          </style>
        </head>
        <body>
          <div class="store-hdr">
            <div>
              <div class="store-name">{{E(store.Name)}}</div>
              <div class="store-sub">{{E(store.BusinessType)}}</div>
              <div class="store-sub">Địa chỉ: {{E(store.Address)}} · Hotline: {{E(store.Hotline)}}</div>
            </div>
            <div style="text-align:right;font-size:12px;color:#475569;">
              <div><strong>Mã chứng từ:</strong> {{E(docCode)}}</div>
              <div>MiniMartPOS (.NET 10)</div>
            </div>
          </div>
          <div class="doc-title">{{E(docTitle)}}</div>
          <div class="doc-sub">Chứng từ điện tử — Đơn vị: {{E(store.Name)}} ({{E(store.BusinessType)}})</div>
          <div class="meta">{{metaGridHtml}}</div>
          {{tableHtml}}
          <div class="sigs">
            <div class="sig-box"><div class="sig-title">{{E(signatures.Sig1)}}</div><div class="sig-note">(Ký, ghi rõ họ tên)</div></div>
            <div class="sig-box"><div class="sig-title">{{E(signatures.Sig2)}}</div><div class="sig-note">(Ký, ghi rõ họ tên)</div></div>
            <div class="sig-box"><div class="sig-title">{{E(signatures.Sig3)}}</div><div class="sig-note">(Ký, ghi rõ họ tên)</div></div>
          </div>
        </body>
        </html>
        """;

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    private static string FmtQty(decimal qty) =>
        qty.ToString("0.###", ViCulture);

    private static string FmtVnd(decimal amount) =>
        $"{string.Format(ViCulture, "{0:N0}", Math.Round(amount, 0, MidpointRounding.AwayFromZero))} đ";

    private static string Csv(string? value)
    {
        var escaped = (value ?? string.Empty).Replace("\"", "\"\"");
        return $"\"{escaped}\"";
    }

    private static string FormatPoStatus(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.DRAFT => "Nháp (Chờ duyệt)",
        PurchaseOrderStatus.APPROVED => "Đã duyệt đặt hàng",
        PurchaseOrderStatus.RECEIVED => "Đã nhập kho",
        PurchaseOrderStatus.CANCELLED => "Đã hủy",
        _ => status.ToString()
    };

    private static string FormatIssueType(StockIssueType type) => type switch
    {
        StockIssueType.EXPIRED => "Xuất hủy hết hạn / cận date",
        StockIssueType.DAMAGED => "Xuất hủy hàng hỏng vỡ",
        StockIssueType.RETURN_SUPPLIER => "Xuất trả Nhà cung cấp",
        StockIssueType.INTERNAL => "Xuất dùng nội bộ",
        _ => type.ToString()
    };
}
