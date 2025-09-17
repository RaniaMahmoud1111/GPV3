using GPV1.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace GPV1.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class FinalMatchController : ControllerBase
    {
        private readonly LostAndFoundContext _context;

        public FinalMatchController(LostAndFoundContext context)
        {
            _context = context;
        }

        [HttpPost("bulk-calculate")]
        public async Task<IActionResult> CalculateAllFinalMatches()
        {
            var lostItems = await _context.Items.Where(i => i.Status == "Lost").ToListAsync();
            var foundItems = await _context.Items.Where(i => i.Status == "Found").ToListAsync();

            int count = 0;

            foreach (var lost in lostItems)
            {
                foreach (var found in foundItems)
                {
                    var imgMatch = await _context.ItemMatches
                        .FirstOrDefaultAsync(m => m.LostItemId == lost.ItemId && m.FoundItemId == found.ItemId);

                    var textMatch = await _context.Matches
                        .FirstOrDefaultAsync(t => t.LostItemId == lost.ItemId && t.FoundItemId == found.ItemId);

                    var blipMatch = await _context.blipmatches
                        .FirstOrDefaultAsync(b => b.lost_item_id == lost.ItemId && b.found_item_id == found.ItemId);

                    if (textMatch == null || blipMatch == null)
                        continue;

                    float finalScore;
                    if (imgMatch == null || imgMatch.Similarity >= 1f)
                    {
                        // Don't include image score if it is null or >= 1
                        finalScore =
                            (1.0253f * (float)textMatch.Matching) +
                            (0.3174f * (float)blipMatch.SimilarityScore);
                    }
                    else
                    {
                        // Include image score only if it is < 1
                        finalScore =
                            (0.3959f * (float)imgMatch.Similarity) +
                            (0.7055f * (float)textMatch.Matching) +
                            (0.1721f * (float)blipMatch.SimilarityScore);
                    }


                    bool alreadyExists = await _context.FinalMatchs.AnyAsync(f =>
                        f.LostItemId == lost.ItemId && f.FoundItemId == found.ItemId);

                    if (alreadyExists)
                        continue;

                    var finalMatch = new FinalMatch
                    {
                        LostItemId = lost.ItemId,
                        FoundItemId = found.ItemId,
                        Matching = finalScore,
                        LostUserId = lost.UserId ?? 0,
                        FoundUserId = found.UserId ?? 0
                    };

                    _context.FinalMatchs.Add(finalMatch);
                    await _context.SaveChangesAsync(); // To get finalMatch.Id

                    count++;
                    // Only send notification if score < 1 and > 0.5
                    if (finalScore < 1f && finalScore > 0.8312f)
                    {
                        string lostMsg = $"We found your lost item! Final match: {finalScore * 100:F1}%";
                        string foundMsg = $"You matched someone's lost item! Final match: {finalScore * 100:F1}%";

                        if (!await NotificationExistsAsync(finalMatch.LostUserId, lostMsg))
                            await AddNotificationAsync(finalMatch.LostUserId, lostMsg, finalMatch.FoundUserId, finalMatch.Id);

                        if (!await NotificationExistsAsync(finalMatch.FoundUserId, foundMsg))
                            await AddNotificationAsync(finalMatch.FoundUserId, foundMsg, finalMatch.LostUserId, finalMatch.Id);
                    }

                }
            }

            return Ok(new { message = $"✅ Done. {count} final matches calculated and saved." });
        }

        private async Task<bool> NotificationExistsAsync(int userId, string message)
        {
            return await _context.Notifications.AnyAsync(n =>
                n.UserId == userId &&
                n.Message == message);
        }

        private async Task AddNotificationAsync(int userId, string message, int relatedUserId, int matchId)
        {
            var notification = new Notification
            {
                UserId = userId,
                Message = message,
                CreatedAt = DateTime.Now,
                IsRead = false,
                IsShown = false,
                RelatedUserId = relatedUserId,
                MatchId = matchId
            };

            _context.Notifications.Add(notification);
            await _context.SaveChangesAsync();
        }

        [HttpGet("notifications/new")]
        [Authorize]
        public async Task<IActionResult> GetNewNotifications()
        {
            var userId = GetUserId();
            if (userId == null) return Unauthorized();

            var notifications = await _context.Notifications
                .Where(n => n.UserId == userId && !n.IsRead)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();

            return Ok(notifications);
        }

        [HttpPut("notifications/{id}/mark-shown")]
        [Authorize]
        public async Task<IActionResult> MarkNotificationAsShown(int id)
        {
            var userId = GetUserId();
            if (userId == null) return Unauthorized();

            var notification = await _context.Notifications
                .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

            if (notification == null)
                return NotFound("Notification not found or you don't have permission to access it.");

            notification.IsRead = true;
            notification.IsShown = true;
            _context.Notifications.Update(notification);
            await _context.SaveChangesAsync();

            return NoContent();
        }

        [HttpDelete("notifications/{id}")]
        [Authorize]
        public async Task<IActionResult> DeleteNotification(int id)
        {
            try
            {
                var userId = GetUserId();
                if (userId == null) return Unauthorized();

                var notification = await _context.Notifications
                    .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

                if (notification == null)
                    return NotFound("Notification not found or you don't have permission to delete it.");

                _context.Notifications.Remove(notification);
                await _context.SaveChangesAsync();

                return NoContent();
            }
            catch (Exception ex)
            {
                return StatusCode(500, $"Internal server error: {ex.Message}");
            }
        }

        [HttpGet("notifications/all")]
        [Authorize]
        public async Task<IActionResult> GetAllUserNotifications()
        {
            var userId = GetUserId();
            if (userId == null) return Unauthorized();

            var notifications = await _context.Notifications
                .Where(n => n.UserId == userId)
                .OrderByDescending(n => n.CreatedAt)
                .ToListAsync();

            return Ok(notifications);
        }

        private int? GetUserId()
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            return int.TryParse(userIdStr, out int userId) ? userId : (int?)null;
        }
    }
}
