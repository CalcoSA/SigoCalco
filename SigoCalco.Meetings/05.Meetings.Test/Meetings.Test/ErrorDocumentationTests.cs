using System.Net;
using System.Net.Http.Json;
using Meetings.Application.Dtos;
using Microsoft.Extensions.DependencyInjection;
using Swashbuckle.AspNetCore.Swagger;

namespace Meetings.Test;

public sealed class ErrorDocumentationTests
{
    [Fact]
    public void All_twenty_operations_document_authentication_authorization_and_unexpected_errors()
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client();
        var doc = factory.Services.GetRequiredService<ISwaggerProvider>().GetSwagger("v1");
        var operations = doc.Paths.Values.SelectMany(p => p.Operations!.Values).ToArray();
        Assert.Equal(20, operations.Length);
        foreach (var operation in operations)
        foreach (var code in new[] { "401", "403", "500" }) Assert.True(operation.Responses!.ContainsKey(code));
        foreach (var path in new[] { "/api/v1/templates", "/api/v1/templates/with-version", "/api/v1/templates/{templateId}", "/api/v1/templates/{templateId}/versions" })
        foreach (var operation in doc.Paths[path].Operations!.Where(p => p.Key.ToString() is "Post" or "Put").Select(p => p.Value))
        foreach (var code in new[] { "400", "409" }) Assert.True(operation.Responses!.ContainsKey(code));
        foreach (var path in new[] { "/api/v1/templates/{templateId}", "/api/v1/templates/{templateId}/versions" })
            Assert.All(doc.Paths[path].Operations!.Values, o => Assert.True(o.Responses!.ContainsKey("404")));
        Assert.All(doc.Paths["/api/v1/template-versions/{templateVersionId}"].Operations!.Values, o => Assert.True(o.Responses!.ContainsKey("404")));
    }

    [Fact]
    public async Task Authentication_authorization_missing_resource_and_duplicate_failures_leave_server_available()
    {
        using var factory = new MeetingsApiFactory(); using var client = factory.Client(); using var anonymous = factory.Client(false);
        await ActaApiTests.AssertFailure(await anonymous.GetAsync("/api/v1/templates"), HttpStatusCode.Unauthorized);
        await ActaApiTests.AssertFailure(await client.GetAsync("/api/v1/actas"), HttpStatusCode.Forbidden);
        await ActaApiTests.AssertFailure(await client.GetAsync("/api/v1/template-versions/2147483647"), HttpStatusCode.NotFound);
        var request = new CreateTemplateDto(1, "Duplicada", "GLOBAL", null);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/templates", request)).StatusCode);
        await ActaApiTests.AssertFailure(await client.PostAsJsonAsync("/api/v1/templates", request), HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/templates")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/templates", request with { Name = "Después del error" })).StatusCode);
    }
}
