using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Text;
using System.Net.Http;
using GPV1.Models;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System;

[Route("api/[controller]")]
[ApiController]
public class SimilarityController : ControllerBase
{
    private readonly LostAndFoundContext _context;
    private readonly HttpClient _httpClient;

    public SimilarityController(LostAndFoundContext context)
    {
        _context = context;
        _httpClient = new HttpClient();
    }

    [HttpPost("compare")]
    public async Task<IActionResult> CompareItems()
    {
        var lostItems = await _context.Items
            .Where(i => i.Status == "Lost")
            .Select(i => new ItemSimilarityDTO
            {
                item_id = i.ItemId,
                description = i.CustomDescription ?? "",
                color = i.Color.ToString(),
                subcategory = i.SubCategoryName ?? null,
                category = i.CategoryName ?? null,
                subsubcategory = i.SubSubCategoryName ?? null,
                user_id = i.UserId ?? 0,
                lost_start_datetime = i.LostStartDateTime,
                lost_end_datetime = i.LostEndDateTime,
                markers = i.Markers.Select(m => new MarkerDTO
                {
                    Latitude = m.Latitude,
                    Longitude = m.Longitude
                }).ToList()
            })
            .ToListAsync();

        var foundItems = await _context.Items
            .Where(i => i.Status == "Found")
            .Select(i => new ItemSimilarityDTO
            {
                item_id = i.ItemId,
                description = i.CustomDescription ?? "",
                color = i.Color.ToString(),
                subcategory = i.SubCategoryName ?? null,
                category = i.CategoryName ?? null,
                subsubcategory = i.SubSubCategoryName ?? null,
                user_id = i.UserId ?? 0,
                found_datetime = i.FoundDateTime,
                markers = i.Markers.Select(m => new MarkerDTO
                {
                    Latitude = m.Latitude,
                    Longitude = m.Longitude
                }).ToList()
            })
            .ToListAsync();

        var payload = new
        {
            lost_items = lostItems,
            found_items = foundItems
        };

        var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });

        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync("http://127.0.0.1:5002/compare", content);
        if (!response.IsSuccessStatusCode)
            return StatusCode(500, "Failed to get response from Flask.");

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var flaskResult = await response.Content.ReadFromJsonAsync<FlaskResult>(options);

        if (flaskResult?.Results != null)
        {
            foreach (var res in flaskResult.Results)
            {
                var existingMatch = await _context.Matches.FirstOrDefaultAsync(m =>
                    m.LostItemId == res.lost_item_id &&
                    m.FoundItemId == res.found_item_id &&
                    m.LostUserId == res.lost_user &&
                    m.FoundUserId == res.found_user);

                Match matchToUse;

                if (existingMatch == null)
                {
                    matchToUse = new Match
                    {
                        LostItemId = res.lost_item_id,
                        FoundItemId = res.found_item_id,
                        Matching = res.matching,
                        LostUserId = res.lost_user,
                        FoundUserId = res.found_user
                    };

                    _context.Matches.Add(matchToUse);
                    await _context.SaveChangesAsync();
                }
                else
                {
                    if (existingMatch.Matching != res.matching)
                    {
                        existingMatch.Matching = res.matching;
                        _context.Matches.Update(existingMatch);
                        await _context.SaveChangesAsync();
                    }

                    matchToUse = existingMatch;
                }

                // Add Notification Logic
                if (res.matching > 0.8312f && res.matching < 1f)
                {
                    string lostMsg = $"Potential match found! Similarity: {res.matching * 100:F1}%";
                    string foundMsg = $"Your item may match a lost one! Similarity: {res.matching * 100:F1}%";

                    if (!await NotificationExistsAsync(res.lost_user, lostMsg))
                        await AddNotificationAsync(res.lost_user, lostMsg, res.found_user, matchToUse.Id);

                    if (!await NotificationExistsAsync(res.found_user, foundMsg))
                        await AddNotificationAsync(res.found_user, foundMsg, res.lost_user, matchToUse.Id);
                }
            }

            return Ok(flaskResult.Results);
        }

        return BadRequest("No results returned from Flask.");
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
}
