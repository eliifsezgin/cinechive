using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>Film keşfet (liste) ve film detay sayfaları. Ziyaretçiler de görüntüleyebilir.</summary>
    [AllowAnonymous]
    public class FilmsController : BaseController
    {
        private const int ReviewPageSize = 5;

        private readonly FilmRepository _films;
        private readonly GenreRepository _genres;
        private readonly DiaryRepository _diary;
        private readonly WatchlistRepository _watchlist;
        private readonly LikeRepository _likes;
        private readonly ListRepository _lists;

        public FilmsController(FilmRepository films, GenreRepository genres, DiaryRepository diary,
            WatchlistRepository watchlist, LikeRepository likes, ListRepository lists)
        {
            _films = films;
            _genres = genres;
            _diary = diary;
            _watchlist = watchlist;
            _likes = likes;
            _lists = lists;
        }

        /// <summary>Arama (başlık/yönetmen), tür + yıl aralığı filtresi, sıralama ve sayfalama. Filtreler query string'de taşınır.</summary>
        public async Task<IActionResult> Index([FromQuery] FilmFilter filter)
        {
            filter.PageSize = 12;
            filter.DirectorId = null; // kullanıcı tarafında yönetmen filtresi arama kutusuyla yapılır
            if (filter.YearFrom.HasValue && filter.YearTo.HasValue && filter.YearFrom > filter.YearTo)
            {
                (filter.YearFrom, filter.YearTo) = (filter.YearTo, filter.YearFrom);
            }

            var vm = new FilmIndexViewModel
            {
                Filter = filter,
                Result = await _films.SearchAsync(filter),
                Genres = await _genres.GetAllAsync()
            };
            return View(vm);
        }

        public async Task<IActionResult> Details(int id, [FromServices] Cinechive.Services.TmdbFilmInfoService tmdbInfo,
            [FromServices] ChatRepository chat,
            CancellationToken cancellationToken, int page = 1)
        {
            var film = await _films.GetByIdAsync(id);
            if (film == null)
            {
                return NotFound();
            }

            var stats = await _films.GetStatsAsync(id);
            var vm = new FilmDetailViewModel
            {
                Film = film,
                AvgRating = stats.Avg,
                LogCount = stats.Logs,
                LikeCount = stats.Likes,
                WatchlistCount = stats.Watchlist,
                RatingDistribution = await _films.GetRatingDistributionAsync(id),
                Reviews = await _diary.GetReviewsForFilmAsync(id, page, ReviewPageSize),
                Similar = await _films.GetSimilarAsync(id, 6),
                Extras = await tmdbInfo.GetExtrasAsync(film.TmdbId, cancellationToken)
            };

            var room = await chat.GetRoomAsync(id, 0); // yalnızca sayılar gösterilir
            vm.ChatMessageCount = room?.MessageCount ?? 0;
            vm.ChatPeopleCount = room?.PeopleCount ?? 0;

            if (User.Identity?.IsAuthenticated == true)
            {
                vm.IsInWatchlist = await _watchlist.ExistsAsync(CurrentUserId, id);
                vm.IsLiked = await _likes.ExistsAsync(CurrentUserId, id);
                vm.MyLogCount = await _diary.CountForUserAndFilmAsync(CurrentUserId, id);
                vm.MyLists = await _lists.GetForUserAsync(CurrentUserId, onlyPublic: false);
            }
            return View(vm);
        }
    }
}
