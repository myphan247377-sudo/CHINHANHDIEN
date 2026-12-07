using System.Text;

namespace DienChiNhanh.Core.Billing;

/// <summary>
/// Chuyển đổi số tiền VND sang chữ tiếng Việt chuẩn hóa đơn điện tử.
/// </summary>
public static class VietnameseNumberWords
{
    private static readonly string[] Digits =
        ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];

    private static readonly string[] Units = ["", "nghìn", "triệu", "tỷ", "nghìn tỷ"];

    public static string ToVietnameseCurrencyWords(long amountVnd)
    {
        if (amountVnd == 0)
        {
            return "Không đồng";
        }

        var negative = amountVnd < 0;
        var number = Math.Abs(amountVnd);

        var groups = new List<int>();
        while (number > 0)
        {
            groups.Add((int)(number % 1000));
            number /= 1000;
        }

        var parts = new List<string>();
        for (var i = groups.Count - 1; i >= 0; i--)
        {
            var g = groups[i];
            if (g == 0)
            {
                continue;
            }

            var readZeroHundred = i < groups.Count - 1;
            var groupText = ReadThreeDigits(g, readZeroHundred);
            if (!string.IsNullOrEmpty(Units[i]))
            {
                groupText = $"{groupText} {Units[i]}";
            }
            parts.Add(groupText);
        }

        var joined = string.Join(" ", parts).Trim();
        if (negative)
        {
            joined = $"âm {joined}";
        }

        return char.ToUpper(joined[0]) + joined[1..] + " đồng";
    }

    private static string ReadThreeDigits(int number, bool readZeroHundred)
    {
        var hundreds = number / 100;
        var tens = (number % 100) / 10;
        var ones = number % 10;

        var sb = new StringBuilder();
        if (hundreds > 0 || readZeroHundred)
        {
            sb.Append(Digits[hundreds]).Append(" trăm");
        }

        if (tens > 1)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(Digits[tens]).Append(" mươi");
        }
        else if (tens == 1)
        {
            if (sb.Length > 0) sb.Append(' ');
            sb.Append("mười");
        }
        else if (ones > 0 && sb.Length > 0)
        {
            sb.Append(" lẻ");
        }

        if (ones > 0)
        {
            if (sb.Length > 0) sb.Append(' ');
            if (ones == 1 && tens > 1)
            {
                sb.Append("mốt");
            }
            else if (ones == 5 && tens >= 1)
            {
                sb.Append("lăm");
            }
            else if (ones == 4 && tens > 1)
            {
                sb.Append("tư");
            }
            else
            {
                sb.Append(Digits[ones]);
            }
        }

        return sb.ToString();
    }
}
