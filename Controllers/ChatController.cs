using Cinechive.Data;
using Cinechive.Services;
using Cinechive.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cinechive.Controllers
{
    /// <summary>Film sohbeti: yalnızca filmi loglayanlar okuyup yazar; diğerleri kilitli sayfayı görür.</summary>
    [Authorize]
    public class ChatController : BaseController
    {
        private const int PageSize = 50;

        private readonly ChatRepository _chat;

        public ChatController(ChatRepository chat)
        {
            _chat = chat;
        }

        public async Task<IActionResult> Index() => View(await _chat.GetMyRoomsAsync(CurrentUserId));

        // GET /Chat/Film/5 — denetim=true: filmi izlememiş yönetici, spoiler'ı göze alarak okur
        public async Task<IActionResult> Film(int id, int? before, bool denetim = false)
        {
            var room = await _chat.GetRoomAsync(id, CurrentUserId);
            if (room == null)
            {
                return NotFound();
            }
            bool moderating = !room.HasWatched && denetim && User.IsAdmin();
            var vm = new ChatViewModel
            {
                Room = room,
                IsUnlocked = room.HasWatched || moderating,
                IsModerating = moderating,
                IsHistory = before.HasValue
            };
            if (vm.IsUnlocked)
            {
                // Bir fazla istenir: gelirse daha eski mesaj var demektir
                vm.Messages = await _chat.GetMessagesAsync(id, CurrentUserId, User.IsAdmin(), moderating, null, before, PageSize + 1);
                if (vm.Messages.Count > PageSize)
                {
                    vm.HasOlder = true;
                    vm.Messages.RemoveAt(0);
                }
            }
            return View(vm);
        }

        // GET /Chat/Yeni/5?after=120 — sayfa açıkken yeni mesajları HTML parçası olarak getirir
        [HttpGet]
        public async Task<IActionResult> Yeni(int id, int after)
        {
            Response.Headers.CacheControl = "no-store";
            var list = await _chat.GetMessagesAsync(id, CurrentUserId, User.IsAdmin(), false, after, null, PageSize);
            return list.Count == 0 ? NoContent() : PartialView("_Messages", list);
        }

        [HttpPost]
        public async Task<IActionResult> Send(int id, string? text, int? replyToId)
        {
            string clean = (text ?? "").Replace("\r\n", "\n").Trim();
            if (clean.Length == 0)
            {
                Error("Mesaj boş olamaz.");
            }
            else if (clean.Length > ChatRepository.MaxLength)
            {
                Error($"Mesaj en fazla {ChatRepository.MaxLength} karakter olabilir.");
            }
            else if (await _chat.GetRoomAsync(id, CurrentUserId) == null)
            {
                return NotFound();
            }
            else
            {
                switch (await _chat.SendAsync(id, CurrentUserId, clean, replyToId))
                {
                    case ChatSendResult.Locked: Error("Bu sohbete yazmak için önce filmi loglamalısın."); break;
                    case ChatSendResult.Duplicate: Error("Bu mesaj az önce gönderildi."); break;
                    case ChatSendResult.TooFast: Error("Çok hızlı yazıyorsun, bir dakika sonra tekrar dene."); break;
                }
            }
            return Room(id);
        }

        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            int filmId = await _chat.DeleteAsync(id, CurrentUserId, User.IsAdmin());
            if (filmId == 0)
            {
                Error("Bu mesajı silemezsin.");
                return RedirectToAction(nameof(Index));
            }
            Success("Mesaj silindi.");
            return Room(filmId);
        }

        private IActionResult Room(int filmId) => RedirectToAction(nameof(Film), "Chat", new { id = filmId }, "yaz");
    }
}
