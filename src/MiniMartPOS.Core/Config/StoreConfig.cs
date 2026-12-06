using System.Globalization;
using System.Text;

namespace MiniMartPOS.Core.Config;

public sealed record PaymentAccountInfo(
    string BankName,
    string BankCode,
    string BankBin,
    string BankAccount,
    string BankAccountName,
    string MomoPhone,
    string MomoName);

public sealed record StoreInfo(
    string Name,
    string Address,
    string Hotline,
    PaymentAccountInfo PaymentAccounts,
    string BusinessType = "Hộ Kinh Doanh (HKD)")
{
    public string BankBin => PaymentAccounts.BankBin;
}

public static class StoreConfig
{
    public static StoreInfo Default { get; } = new(
        Name: "2K-MINISHOP AND FOOD",
        Address: "48 Hồ Biểu Chánh, Hòa Cường, Đà Nẵng",
        Hotline: "0903456789",
        PaymentAccounts: new PaymentAccountInfo(
            BankName: "MB Bank",
            BankCode: "MB",
            BankBin: "970422",
            BankAccount: "0903456789",
            BankAccountName: "HKD 2K-MINISHOP AND FOOD",
            MomoPhone: "0903456789",
            MomoName: "HKD 2K-MINISHOP AND FOOD"),
        BusinessType: "Hộ Kinh Doanh (HKD)");
}

public enum QrPaymentMode
{
    Bank,
    Momo,
    None
}

public static class QrPayloadBuilder
{
    private const string NapasAid = "A000000727";
    private const string NapasTransferToAccountService = "QRIBFTTA";
    private const string CurrencyVnd = "704";

    public static string BuildPayload(QrPaymentMode mode, string orderCode, decimal totalAmount, StoreInfo? store = null)
    {
        if (mode == QrPaymentMode.None)
        {
            return string.Empty;
        }

        var info = store ?? StoreConfig.Default;
        var accounts = info.PaymentAccounts;
        var amountInt = (long)Math.Round(totalAmount, 0, MidpointRounding.AwayFromZero);
        var transferNote = $"TT {orderCode}";

        if (mode == QrPaymentMode.Momo)
        {
            return $"2|99|{accounts.MomoPhone}|{accounts.MomoName}||0|0|{amountInt}|{transferNote}|transfer_myqr";
        }

        return BuildVietQrEmvCoPayload(accounts.BankBin, accounts.BankAccount, amountInt, transferNote);
    }

    public static string BuildVietQrEmvCoPayload(string bankBin, string bankAccount, long amountVnd, string transferNote)
    {
        var sb = new StringBuilder(160);

        // 00: Payload Format Indicator (EMVCo MPM v01)
        sb.Append(Tlv("00", "01"));
        // 01: Point of Initiation Method (12 = Dynamic QR)
        sb.Append(Tlv("01", "12"));

        // 38: Merchant Account Information (NAPAS247 VietQR)
        var beneficiaryOrg = Tlv("00", bankBin.Trim()) + Tlv("01", bankAccount.Trim());
        var napasMerchantInfo =
            Tlv("00", NapasAid) +
            Tlv("01", beneficiaryOrg) +
            Tlv("02", NapasTransferToAccountService);
        sb.Append(Tlv("38", napasMerchantInfo));

        // 53: Transaction Currency (VND = 704)
        sb.Append(Tlv("53", CurrencyVnd));

        // 54: Transaction Amount (rounded integer VND)
        if (amountVnd > 0)
        {
            sb.Append(Tlv("54", amountVnd.ToString(CultureInfo.InvariantCulture)));
        }

        // 58: Country Code (VN)
        sb.Append(Tlv("58", "VN"));

        // 62: Additional Data Field Template (08 = Purpose of Transaction)
        var cleanNote = (transferNote ?? string.Empty).Trim();
        if (!string.IsNullOrEmpty(cleanNote))
        {
            sb.Append(Tlv("62", Tlv("08", cleanNote)));
        }

        // 63: CRC-16/CCITT-FALSE (polynomial 0x1021, initial value 0xFFFF)
        sb.Append("6304");
        var crc = ComputeCrc16CcittFalse(sb.ToString());
        sb.Append(crc);

        return sb.ToString();
    }

    public static string ComputeCrc16CcittFalse(string input)
    {
        var bytes = Encoding.UTF8.GetBytes(input);
        ushort crc = 0xFFFF;

        foreach (var b in bytes)
        {
            crc ^= (ushort)(b << 8);
            for (var bit = 0; bit < 8; bit++)
            {
                if ((crc & 0x8000) != 0)
                {
                    crc = (ushort)((crc << 1) ^ 0x1021);
                }
                else
                {
                    crc <<= 1;
                }
            }
        }

        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    private static string Tlv(string tag, string value)
    {
        var byteLen = Encoding.UTF8.GetByteCount(value);
        return $"{tag}{byteLen:D2}{value}";
    }
}
