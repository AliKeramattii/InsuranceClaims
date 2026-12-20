using System.Net;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class InAppNotificationTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/api/notifications")]
    [InlineData("/api/personal/notifications")]
    public async Task AnonymousRequestsCannotReadOrChangeTheInbox(string path)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient anonymous = host.Anonymous();
        using HttpResponseMessage list = await anonymous.GetAsync(path, Cancel);
        using HttpResponseMessage count = await anonymous.GetAsync(path + "/unread-count", Cancel);
        using HttpResponseMessage markRead = await anonymous.PostAsync($"{path}/{Guid.NewGuid()}/read", null, Cancel);
        Assert.Equal(HttpStatusCode.Unauthorized, list.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, count.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, markRead.StatusCode);
    }

    [Fact]
    public async Task SessionWithoutMembershipCannotUseTheBrokerageInbox()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        using HttpClient signedIn = await host.SignedInWithoutDatabaseAsync(Guid.NewGuid(), membershipId: null);
        using HttpResponseMessage list = await signedIn.GetAsync("/api/notifications", Cancel);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
    }

    [Fact]
    public async Task OnlyApprovedAndImplementedEventMappingsAreRegistered()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync();
        await using var scope = host.Services.CreateAsyncScope();
        var consumer = scope.ServiceProvider.GetRequiredService<IInAppNotificationConsumer>();
        Assert.Equal(["AssessmentOffer.Created", "Assignment.Created", "Case.Closed", "Case.Registered",
            "ClaimResponseRecorded", "DocumentRequest.Created", "DocumentResponse.Reviewed",
            "ExternalPaymentCorrected", "ExternalPaymentHeld", "ExternalPaymentRecorded", "ExternalPaymentReported",
            "ExternalPaymentVoided", "Report.CorrectionRequested", "Report.Submitted"],
            consumer.EventTypes.Order(StringComparer.Ordinal));
    }
}
