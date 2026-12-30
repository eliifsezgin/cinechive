namespace Cinechive.Models
{
    /// <summary>Hata sayfaları için model. Teknik detay kullanıcıya gösterilmez, yalnızca istek kimliği.</summary>
    public class ErrorViewModel
    {
        public int StatusCode { get; set; } = 500;
        public string? RequestId { get; set; }
        public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    }
}
