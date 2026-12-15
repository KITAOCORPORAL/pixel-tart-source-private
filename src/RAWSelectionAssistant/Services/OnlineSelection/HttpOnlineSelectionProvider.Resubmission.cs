using System.Net.Http;
using System.Net.Http.Json;
using PixelTart.SelectionApi.Contracts;
using RAWSelectionAssistant.Core.Services.OnlineSelection;

namespace RAWSelectionAssistant.Services.OnlineSelection;

public sealed partial class HttpOnlineSelectionProvider
{
    public Task<OnlineSelectionProviderResult<bool>> ReopenCustomerSelectionAsync(Guid id, int version, long revision,
        CancellationToken ct = default) => Run(async () =>
    {
        var a = AccessFor(id);
        using var request = Request(HttpMethod.Post, $"/v1/selection-projects/{id}/reopen", a.OwnerToken);
        request.Content = JsonContent.Create(new ReopenSelectionRequest(version, revision, $"reopen-{id:N}-v{version}-r{revision}"), options: Json);
        var result = await Parse<ReopenSelectionResponse>(await client.SendAsync(request, ct), ct);
        if (result.ProjectId != id || result.SelectionVersion != version + 1 || result.Revision <= revision || result.IsLocked)
            throw new ServiceException("ResultIdentityMismatch", "重新提交授权身份无效，未替换已有确认。");
        access[id] = a with { Version = result.SelectionVersion, Revision = result.Revision, AppliedRevision = 0 };
        await Save(ct);
        return true;
    }, ct);
}
