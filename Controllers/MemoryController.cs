using Cinechive.Data;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>Anılarım: yalnızca oturumdaki kullanıcının kendi anıları.</summary>
    [Authorize]
    public class MemoryController : BaseController
    {
        private const int PageSize = 12;

        private readonly MemoryRepository _memories;

        public MemoryController(MemoryRepository memories)
        {
            _memories = memories;
        }

        public async Task<IActionResult> Index([FromQuery] MemoryFilter filter)
        {
            var all = await _memories.GetAllAsync(CurrentUserId);
            var tr = MemoryIndexViewModel.Tr;

            string? person = filter.Kisi?.Trim(), place = filter.Yer?.Trim();
            var matched = all.Where(m =>
                (string.IsNullOrEmpty(person) || m.People.Contains(person, tr))
                && (string.IsNullOrEmpty(place) || tr.Equals(m.Memory.Place, place))
                && (filter.Mood == null || m.Memory.Mood == filter.Mood)).ToList();

            int page = PagedResult<MemoryItem>.NormalizePage(filter.Page);
            var vm = new MemoryIndexViewModel
            {
                Filter = filter,
                TotalCount = all.Count,
                Result = new PagedResult<MemoryItem>(matched.Skip((page - 1) * PageSize).Take(PageSize).ToList(), matched.Count, page, PageSize),
                OnThisDay = await _memories.GetOnThisDayAsync(CurrentUserId, DateTime.Today, 6),
                WithoutMemory = await _memories.GetWithoutMemoryAsync(CurrentUserId, 6),
                People = Top(all.SelectMany(m => m.People.Distinct(tr))),
                Places = Top(all.Where(m => m.Memory.Place != null).Select(m => m.Memory.Place!)),
                Moods = all.Where(m => Mood.Find(m.Memory.Mood) != null)
                    .GroupBy(m => m.Memory.Mood)
                    .Select(g => new MoodStat(Mood.Find(g.Key)!, g.Count(), g.Average(x => x.Rating)))
                    .OrderByDescending(x => x.Count).ThenBy(x => x.Mood.Id).ToList()
            };
            return View(vm);
        }

        private static List<MemoryCount> Top(IEnumerable<string> names) => names
            .GroupBy(n => n, MemoryIndexViewModel.Tr)
            .Select(g => new MemoryCount(g.First(), g.Count()))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name, MemoryIndexViewModel.Tr)
            .Take(8).ToList();
    }
}
