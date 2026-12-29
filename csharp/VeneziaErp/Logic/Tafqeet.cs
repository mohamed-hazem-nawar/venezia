namespace VeneziaErp.Logic;

/// <summary>
/// تفقيط المبالغ بالعربي — نقل حرفي من sales/tafqeet.py:
/// تحويل الرقم لكلمات (جنيه مصري / دولار) مع القروش.
/// </summary>
public static class Tafqeet
{
    static readonly string[] Ones =
    {
        "", "واحد", "اثنان", "ثلاثة", "أربعة", "خمسة", "ستة", "سبعة", "ثمانية", "تسعة", "عشرة",
        "أحد عشر", "اثنا عشر", "ثلاثة عشر", "أربعة عشر", "خمسة عشر", "ستة عشر", "سبعة عشر", "ثمانية عشر", "تسعة عشر"
    };
    static readonly string[] Tens = { "", "", "عشرون", "ثلاثون", "أربعون", "خمسون", "ستون", "سبعون", "ثمانون", "تسعون" };
    static readonly string[] Hund = { "", "مائة", "مئتان", "ثلاثمائة", "أربعمائة", "خمسمائة", "ستمائة", "سبعمائة", "ثمانمائة", "تسعمائة" };
    static readonly (string One, string Two, string Many)[] Scale =
    {
        ("", "", ""), ("ألف", "ألفان", "آلاف"), ("مليون", "مليونان", "ملايين"),
        ("مليار", "ملياران", "مليارات"), ("تريليون", "تريليونان", "تريليونات")
    };

    /// <summary>تفقيط رقم من 0 لـ 999 (_three).</summary>
    static string Three(int n)
    {
        var outp = new List<string>();
        int h = n / 100, r = n % 100;
        if (h != 0) outp.Add(Hund[h]);
        if (r != 0)
        {
            if (r < 20) outp.Add(Ones[r]);
            else
            {
                int t = r / 10, o = r % 10;
                outp.Add(o != 0 ? (Ones[o] + " و" + Tens[t]) : Tens[t]);
            }
        }
        return string.Join(" و", outp);
    }

    /// <summary>اسم المجموعة (ألف/مليون…) حسب العدد (_group).</summary>
    static string Group(int n, int scaleIdx)
    {
        string word = Three(n);
        var (one, two, many) = Scale[scaleIdx];
        if (scaleIdx == 0) return word;
        if (n == 1) return one;
        if (n == 2) return two;
        if (n >= 3 && n <= 10) return word + " " + many;
        return word + " " + one;
    }

    static string IntToWords(long num)
    {
        if (num == 0) return "صفر";
        var groups = new List<(int Rem, int Idx)>();
        int i = 0;
        while (num > 0)
        {
            long rem = num % 1000; num /= 1000;
            if (rem != 0) groups.Add(((int)rem, i));
            i++;
        }
        groups.Reverse();
        var parts = groups.Select(g => Group(g.Rem, g.Idx)).Where(p => p.Length > 0);
        return string.Join(" و", parts);
    }

    /// <summary>المبلغ بالكلمات بالعربي. currency: EGP جنيه / USD دولار.</summary>
    public static string Of(double amount, string currency = "EGP")
    {
        amount = Math.Round(amount, 2, MidpointRounding.ToEven);
        bool neg = amount < 0;
        amount = Math.Abs(amount);
        long pounds = (long)amount;
        int cents = (int)Math.Round((amount - pounds) * 100, MidpointRounding.ToEven);
        if (cents == 100) { pounds += 1; cents = 0; }

        string maj, maj1, maj2, minor;
        if (currency == "USD") { maj = "دولاراً"; maj1 = "دولار"; maj2 = "دولاران"; minor = "سنتاً"; }
        else { maj = "جنيهاً"; maj1 = "جنيه"; maj2 = "جنيهان"; minor = "قرشاً"; }

        string Unit(long n, string one, string two, string word) => n == 1 ? one : n == 2 ? two : word;

        var outp = new List<string>();
        if (pounds != 0) outp.Add(IntToWords(pounds) + " " + Unit(pounds, maj1, maj2, maj));
        if (cents != 0)
            outp.Add(IntToWords(cents) + " " + Unit(cents, minor.Replace("اً", ""), minor.Replace("اً", "ان"), minor));
        if (outp.Count == 0) outp.Add("صفر " + maj1);
        string text = string.Join(" و", outp);
        return (neg ? "سالب " : "") + "فقط " + text + " لا غير";
    }
}
