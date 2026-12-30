namespace Cinechive.ViewModels
{
    /// <summary>Sayfalama partial view'ının ihtiyaç duyduğu ortak bilgiler.</summary>
    public interface IPagedResult
    {
        int Page { get; }
        int PageSize { get; }
        int TotalCount { get; }
        int TotalPages { get; }
    }

    /// <summary>OFFSET/FETCH ile getirilen bir sayfalık veri + toplam kayıt sayısı.</summary>
    public class PagedResult<T> : IPagedResult
    {
        public List<T> Items { get; set; } = new();
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalCount { get; set; }
        public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

        public PagedResult() { }

        public PagedResult(List<T> items, int totalCount, int page, int pageSize)
        {
            Items = items;
            TotalCount = totalCount;
            Page = page;
            PageSize = pageSize;
        }

        /// <summary>Geçersiz sayfa numarasını 1'e çeker.</summary>
        public static int NormalizePage(int page) => page < 1 ? 1 : page;
    }
}
