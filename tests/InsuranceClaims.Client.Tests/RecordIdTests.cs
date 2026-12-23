using Bunit;
using InsuranceClaims.Client.Components;
using Microsoft.JSInterop;
using Xunit;

namespace InsuranceClaims.Client.Tests;

public sealed class RecordIdTests : ClientTestContext
{
    private static readonly Guid Id = Guid.Parse("5ce0a000-0000-4000-8000-0000000a1b2c");

    [Fact]
    public void ListsShowTheExportFormAndKeepTheWholeIdentifierForPointers()
    {
        IRenderedComponent<RecordId> id = Render<RecordId>(x => x.Add(p => p.Value, Id));

        AngleSharp.Dom.IElement text = id.Find("bdi");
        Assert.Equal("…0a1b2c", text.TextContent);
        Assert.Equal("ltr", text.GetAttribute("dir"));
        Assert.Equal(Id.ToString(), text.GetAttribute("title"));
        Assert.Empty(id.FindAll("button, [role=status]"));
        Assert.Equal("…0a1b2c", RecordId.Short(Id));
        Assert.Equal("ثبت نشده", RecordId.Short((Guid?)null));
    }

    [Fact]
    public void DetailFieldShowsAndCopiesTheWholeIdentifier()
    {
        JSInterop.SetupVoid("navigator.clipboard.writeText", Id.ToString()).SetVoidResult();
        IRenderedComponent<RecordId> id = Render<RecordId>(x => x.Add(p => p.Value, Id).Add(p => p.Full, true).Add(p => p.Copy, true));

        Assert.Equal(Id.ToString(), id.Find("bdi").TextContent);
        Assert.Null(id.Find("bdi").GetAttribute("title"));
        AngleSharp.Dom.IElement copy = id.Find("button");
        Assert.Equal("button", copy.GetAttribute("type"));
        Assert.Equal("رونوشت شناسهٔ کامل", copy.GetAttribute("aria-label"));
        Assert.Contains(copy.TextContent.Trim(), copy.GetAttribute("aria-label"));
        copy.Click();

        id.WaitForAssertion(() => Assert.Equal("شناسهٔ کامل رونوشت شد.", id.Find("[role=status]").TextContent));
        Assert.Equal(Id.ToString(), JSInterop.VerifyInvoke("navigator.clipboard.writeText").Arguments[0]);
    }

    [Fact]
    public void RefusedClipboardTellsTheUserToCopyByHand()
    {
        JSInterop.SetupVoid("navigator.clipboard.writeText", Id.ToString()).SetException(new JSException("denied"));
        IRenderedComponent<RecordId> id = Render<RecordId>(x => x.Add(p => p.Value, Id).Add(p => p.Copy, true));

        Assert.Equal("…0a1b2c", id.Find("bdi").TextContent);
        id.Find("button").Click();

        id.WaitForAssertion(() => Assert.Contains("دستی رونوشت", id.Find("[role=status]").TextContent));
    }
}
