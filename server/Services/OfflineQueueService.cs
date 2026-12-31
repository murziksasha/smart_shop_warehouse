using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SoftForTorg.Server.Data;
using SoftForTorg.Server.Domain;
using SoftForTorg.Shared;

namespace SoftForTorg.Server.Services;

public class OfflineQueueService(AppDbContext db, DocumentService documents, ILogger<OfflineQueueService> log)
{
    public async Task<object> EnqueueAsync(string clientKey, string payloadJson, Guid? userId = null)
    {
        var existing = await db.OfflineQueue.FirstOrDefaultAsync(x => x.ClientKey == clientKey);
        if (existing is not null)
        {
            return new
            {
                existing.Id,
                existing.Status,
                existing.ResultDocumentId,
                existing.Error,
                dedup = true
            };
        }

        var item = new OfflineQueueItem
        {
            ClientKey = clientKey,
            PayloadJson = payloadJson,
            UserId = userId,
            Status = OfflineQueueStatus.Pending
        };
        db.OfflineQueue.Add(item);
        await db.SaveChangesAsync();

        // Спробувати обробити одразу
        await ProcessOneAsync(item.Id);
        item = await db.OfflineQueue.FindAsync(item.Id) ?? item;
        return new
        {
            item.Id,
            item.Status,
            item.ResultDocumentId,
            item.Error,
            dedup = false
        };
    }

    public async Task ProcessPendingAsync(int take = 50)
    {
        var pending = await db.OfflineQueue
            .Where(x => x.Status == OfflineQueueStatus.Pending)
            .OrderBy(x => x.CreatedAt)
            .Take(take)
            .Select(x => x.Id)
            .ToListAsync();
        foreach (var id in pending)
            await ProcessOneAsync(id);
    }

    public async Task ProcessOneAsync(Guid id)
    {
        var item = await db.OfflineQueue.FindAsync(id);
        if (item is null || item.Status != OfflineQueueStatus.Pending) return;

        try
        {
            var req = JsonSerializer.Deserialize<CreateDocumentRequest>(item.PayloadJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidOperationException("Порожній payload.");

            var userId = item.UserId ?? await db.Users.Select(u => u.Id).FirstAsync();
            req = req with { PostImmediately = true, SkipFiscal = false };
            var doc = await documents.CreateAsync(req, userId);

            item.Status = OfflineQueueStatus.Processed;
            item.ResultDocumentId = doc.Id;
            item.ProcessedAt = DateTime.UtcNow;
            item.Error = null;
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Offline queue item {Id} failed", id);
            item.Status = OfflineQueueStatus.Failed;
            item.Error = ex.Message;
            item.ProcessedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync();
    }

    public async Task<List<OfflineQueueItem>> ListAsync(int take = 100) =>
        await db.OfflineQueue.OrderByDescending(x => x.CreatedAt).Take(take).ToListAsync();
}
