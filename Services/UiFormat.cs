using System.Globalization;

namespace Cinechive.Services
{
    /// <summary>
    /// Görünüm biçimlendirme yardımcıları. CSS değerleri (width: 72.5%) Türkçe kültürde virgüllü
    /// yazılmasın diye InvariantCulture ile üretilir.
    /// </summary>
    public static class UiFormat
    {
        private static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>
        /// Arama kelimelerini metinde &lt;mark&gt; ile vurgular (Türkçe harf/aksan duyarsız).
        /// Metin parça parça HTML-encode edilir; sadeleştirme harf sayısını değiştirirse vurgu yapılmaz, metin düz gösterilir.
        /// </summary>
        public static Microsoft.AspNetCore.Html.IHtmlContent Highlight(string? text, IReadOnlyList<string> tokens)
        {
            text ??= string.Empty;
            string folded = Cinechive.Data.SqlHelper.Fold(text);
            // Fold baştaki/sondaki boşluğu kırpar; uzunluk karşılaştırması kırpılmış metinle yapılır
            string trimmed = text.Trim();
            if (tokens.Count == 0 || folded.Length != trimmed.Length)
            {
                return new Microsoft.AspNetCore.Html.HtmlString(System.Net.WebUtility.HtmlEncode(text));
            }
            var marks = new bool[trimmed.Length];
            foreach (var t in tokens)
            {
                int i = 0;
                while (t.Length > 0 && (i = folded.IndexOf(t, i, StringComparison.Ordinal)) >= 0)
                {
                    for (int k = i; k < i + t.Length; k++) marks[k] = true;
                    i += t.Length;
                }
            }
            var sb = new System.Text.StringBuilder();
            int pos = 0;
            while (pos < trimmed.Length)
            {
                int end = pos;
                while (end < trimmed.Length && marks[end] == marks[pos]) end++;
                string part = System.Net.WebUtility.HtmlEncode(trimmed[pos..end]);
                sb.Append(marks[pos] ? "<mark>" + part + "</mark>" : part);
                pos = end;
            }
            return new Microsoft.AspNetCore.Html.HtmlString(sb.ToString());
        }

        /// <summary>CSS yüzde değeri, ör. "72.5".</summary>
        public static string Percent(double value)
        {
            double clamped = Math.Max(0, Math.Min(100, value));
            return clamped.ToString("0.##", CultureInfo.InvariantCulture);
        }

        /// <summary>Puanı yıldız genişliği yüzdesine çevirir (5 yıldız = %100).</summary>
        public static string StarPercent(decimal? rating)
        {
            return Percent(rating.HasValue ? (double)rating.Value / 5.0 * 100.0 : 0);
        }

        /// <summary>Puanı "4,5" biçiminde gösterir.</summary>
        public static string Rating(decimal? rating)
        {
            return rating.HasValue ? rating.Value.ToString("0.0", Tr) : "-";
        }

        public static string Date(DateTime value) => value.ToString("dd MMM yyyy", Tr);

        public static string DateTimeShort(DateTime? value) => value.HasValue ? value.Value.ToString("dd.MM.yyyy HH:mm", Tr) : "-";

        /// <summary>"az önce", "5 dk önce", "3 sa önce", "dün", "4 gün önce"; bir haftadan eskiyse tarih.</summary>
        public static string TimeAgo(DateTime value)
        {
            var diff = DateTime.Now - value;
            if (diff.TotalMinutes < 1) return "az önce";
            if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes} dk önce";
            if (diff.TotalHours < 24) return $"{(int)diff.TotalHours} sa önce";
            if (diff.TotalDays < 2) return "dün";
            if (diff.TotalDays < 7) return $"{(int)diff.TotalDays} gün önce";
            return Date(value);
        }

        public static string Duration(int minutes) => minutes >= 60 ? $"{minutes / 60} sa {minutes % 60} dk" : $"{minutes} dk";

        /// <summary>Afiş kutusu için başlığa göre sabit bir renk tonu (0-359).</summary>
        public static int PosterHue(string title)
        {
            int hash = 17;
            foreach (char ch in title)
            {
                hash = unchecked(hash * 31 + ch);
            }
            return Math.Abs(hash % 360);
        }

        /// <summary>
        /// Görünümde &lt;img src&gt; olarak kullanılabilecek afiş adresi; uygun değilse null (CSS kutusu gösterilir).
        /// Yalnızca wwwroot/posters altındaki yerel yollar ve https bağlantıları kabul edilir.
        /// </summary>
        public static string? SafePosterUrl(string? posterUrl)
        {
            if (string.IsNullOrWhiteSpace(posterUrl))
            {
                return null;
            }
            string url = posterUrl.Trim();
            if (PosterStorage.TryGetLocalFileName(url, out _))
            {
                return url;
            }
            return PosterStorage.IsValidHttpsLink(url) ? url : null;
        }

        public static string Initials(string text)
        {
            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            if (parts.Length == 1) return parts[0].Substring(0, 1).ToUpper(Tr);
            return (parts[0].Substring(0, 1) + parts[^1].Substring(0, 1)).ToUpper(Tr);
        }
    }
}
