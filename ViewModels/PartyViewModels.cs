using System.ComponentModel.DataAnnotations;

namespace Cinechive.ViewModels
{
    /// <summary>Gecenin durumu (WatchParties.Status).</summary>
    public enum PartyStatus { Open = 0, Decided = 1, Cancelled = 2 }

    /// <summary>Davetlinin yanıtı (PartyMembers.Status).</summary>
    public enum PartyReply { Invited = 0, Joined = 1, Declined = 2 }

    /// <summary>Film önerme sonucu.</summary>
    public enum PartyAddResult { Ok = 0, NotAllowed = 1, Duplicate = 2, Limit = 3, FilmMissing = 4 }

    /// <summary>Geceler listesindeki kart.</summary>
    public class PartyListItem
    {
        public int PartyId { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime EventDate { get; set; }
        public PartyStatus Status { get; set; }
        public PartyReply MyReply { get; set; }
        public string HostUsername { get; set; } = string.Empty;
        public bool IsHost { get; set; }
        public int JoinedCount { get; set; }
        public int FilmCount { get; set; }
        public string? WinnerTitle { get; set; }
        public int? WinnerYear { get; set; }
        public string? WinnerPosterUrl { get; set; }
        public bool IsPast => Status == PartyStatus.Cancelled || EventDate.Date < DateTime.Today;
    }

    public class PartyInfo
    {
        public int PartyId { get; set; }
        public int HostId { get; set; }
        public string HostUsername { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Note { get; set; }
        public DateTime EventDate { get; set; }
        public PartyStatus Status { get; set; }
        public int? WinnerFilmId { get; set; }
        public bool WasTie { get; set; }
        public PartyReply MyReply { get; set; }
    }

    public class PartyMember
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public PartyReply Reply { get; set; }
        public int VoteCount { get; set; }
    }

    /// <summary>Önerilen film: oylar ve daha önce izlemiş olan katılımcılar.</summary>
    public class PartyFilm
    {
        public int FilmId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int ReleaseYear { get; set; }
        public int DurationMinutes { get; set; }
        public string? PosterUrl { get; set; }
        public int? AddedBy { get; set; }
        public string? AddedByUsername { get; set; }
        public int Votes { get; set; }
        public bool VotedByMe { get; set; }
        public string? Voters { get; set; }
        public string? SeenBy { get; set; }
    }

    /// <summary>Davet edilebilecek kişi (takip ettiğin ya da seni takip eden).</summary>
    public class PartyCandidate
    {
        public int UserId { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
    }

    public class PartyDetailsViewModel
    {
        public PartyInfo Party { get; set; } = new();
        public int CurrentUserId { get; set; }
        public List<PartyMember> Members { get; set; } = new();
        public List<PartyFilm> Films { get; set; } = new();
        public List<MatchFilm> Suggestions { get; set; } = new();
        public List<PartyCandidate> Candidates { get; set; } = new();
        public bool IsHost => Party.HostId == CurrentUserId;
        public bool CanTakePart => Party.Status == PartyStatus.Open && Party.MyReply == PartyReply.Joined;
        public PartyFilm? Winner => Films.FirstOrDefault(f => f.FilmId == Party.WinnerFilmId);
    }

    public class PartyFormViewModel : IValidatableObject
    {
        [Required(ErrorMessage = "Geceye bir ad ver.")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Ad 3 ile 100 karakter arasında olmalıdır.")]
        [Display(Name = "Gecenin adı")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Tarih ve saat zorunludur.")]
        [Display(Name = "Tarih ve saat")]
        public DateTime? EventDate { get; set; }

        [StringLength(300, ErrorMessage = "Not en fazla 300 karakter olabilir.")]
        [Display(Name = "Not (isteğe bağlı)")]
        public string? Note { get; set; }

        public List<int> Invitees { get; set; } = new();

        /// <summary>Yalnızca gösterim için; formdan alınmaz.</summary>
        public List<PartyCandidate> Candidates { get; set; } = new();

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (EventDate.HasValue && EventDate.Value < DateTime.Now)
            {
                yield return new ValidationResult("Tarih geçmişte olamaz.", new[] { nameof(EventDate) });
            }
            else if (EventDate.HasValue && EventDate.Value > DateTime.Now.AddYears(1))
            {
                yield return new ValidationResult("Tarih en fazla bir yıl sonrası olabilir.", new[] { nameof(EventDate) });
            }
        }
    }
}
