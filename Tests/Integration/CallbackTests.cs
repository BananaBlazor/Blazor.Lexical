using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Tests.Integration;

/// <summary>
/// Exercises the JS -> .NET callback path: the debounced update listener calls
/// OnContentChangedInternal, which raises the OnContentChanged EventCallback.
/// </summary>
public class CallbackTests : HarnessTestBase
{
    public CallbackTests(HarnessFixture fx) : base(fx) { }

    protected override string Route => "harness/callbacks";

    protected override string ReadySelector =>
        "#editor-payload-html[data-lexical-editor='true']";

    [Fact]
    public async Task Typing_RaisesOnContentChanged_WithText()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-main", "callback fired");

        await Expect(page.Locator("#change-log")).ToHaveTextAsync("callback fired");
    }

    [Fact]
    public async Task SetText_AlsoRaisesOnContentChanged()
    {
        var page = await OpenAsync();

        await page.ClickAsync("#btn-set");

        await Expect(page.Locator("#change-log")).ToHaveTextAsync("Set via C#");
    }

    [Fact]
    public async Task ChangeCallback_IsDebounced_NotOncePerKeystroke()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-main", "abcdefghij"); // 10 keystrokes
        await Expect(page.Locator("#change-log")).ToHaveTextAsync("abcdefghij");

        // Debounced: far fewer callbacks than keystrokes.
        var countText = await page.Locator("#change-count").TextContentAsync();
        var count = int.Parse(countText!);
        Assert.InRange(count, 1, 5);
    }

    /// <summary>
    /// Hosts read the channel as a dirty signal, so an update that only moves the
    /// selection must not raise it. The selection channel still sees those updates,
    /// which proves they happened.
    /// </summary>
    [Fact]
    public async Task MovingTheSelection_DoesNotRaiseOnContentChanged()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-notify", "hello world");
        await Expect(page.Locator("#notify-change")).ToHaveTextAsync("hello world");
        // Let the typing's own push settle before taking the baseline.
        await page.WaitForTimeoutAsync(400);
        var changes = await page.Locator("#notify-change-count").TextContentAsync();
        var selections = await page.Locator("#notify-sel-count").TextContentAsync();

        // A click inside the text, then arrow keys: collapsed moves only.
        await page.Locator("#editor-notify p").ClickAsync(new() { Position = new() { X = 5, Y = 5 } });
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("ArrowLeft");
        await page.Keyboard.PressAsync("End");
        // A ranged selection is still selection-only, and changes the selection state.
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await Expect(page.Locator("#notify-sel-text")).ToHaveTextAsync("ld");
        await Expect(page.Locator("#notify-sel-count")).Not.ToHaveTextAsync(selections!);

        // Well past the content debounce: the count must not have moved.
        await page.WaitForTimeoutAsync(500);
        await Expect(page.Locator("#notify-change-count")).ToHaveTextAsync(changes!);
    }

    /// <summary>The same guarantee under SignalOnly, where the host can't compare bodies.</summary>
    [Fact]
    public async Task MovingTheSelection_DoesNotRaiseTheSignal()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-signal", "hello world");
        await Expect(page.Locator("#signal-count")).Not.ToHaveTextAsync("0");
        await page.WaitForTimeoutAsync(400);
        var before = await page.Locator("#signal-count").TextContentAsync();

        await page.Locator("#editor-signal p").ClickAsync(new() { Position = new() { X = 5, Y = 5 } });
        await page.Keyboard.PressAsync("ArrowRight");
        await page.Keyboard.PressAsync("ArrowLeft");
        await page.Keyboard.PressAsync("End");

        await page.WaitForTimeoutAsync(500);
        await Expect(page.Locator("#signal-count")).ToHaveTextAsync(before!);
    }

    /// <summary>
    /// The selection filter must not swallow edits that aren't typing: a delete and a
    /// format each still push, once per debounce.
    /// </summary>
    [Fact]
    public async Task DeletingAndFormatting_StillRaiseOnContentChanged_OncePerDebounce()
    {
        var page = await OpenAsync();
        var count = page.Locator("#notify-change-count");

        await TypeAsync(page, "#editor-notify", "hello world");
        await Expect(page.Locator("#notify-change")).ToHaveTextAsync("hello world");
        await page.WaitForTimeoutAsync(400);
        var baseline = int.Parse((await count.TextContentAsync())!);

        await page.Keyboard.PressAsync("Backspace");
        await Expect(page.Locator("#notify-change")).ToHaveTextAsync("hello worl");
        await page.WaitForTimeoutAsync(400);
        await Expect(count).ToHaveTextAsync((baseline + 1).ToString());

        // Selecting is free; bolding the selection is one more push.
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await page.Keyboard.PressAsync("Shift+ArrowLeft");
        await page.ClickAsync(".harness-notify [aria-label='Bold']");
        await Expect(page.Locator("#editor-notify strong")).ToHaveTextAsync("rl");
        await page.WaitForTimeoutAsync(400);
        await Expect(count).ToHaveTextAsync((baseline + 2).ToString());
    }

    /// <summary>
    /// SignalOnly keeps the channel but drops the payload: the subscriber learns that
    /// the document changed without the document crossing the bridge on every tick.
    /// </summary>
    [Fact]
    public async Task SignalOnlyPayload_FiresTheCallback_WithNoText()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-signal", "not shipped");

        // The callback fired…
        await Expect(page.Locator("#signal-count")).Not.ToHaveTextAsync("0");
        // …carrying an empty argument rather than the text just typed.
        await Expect(page.Locator("#signal-arg-length")).ToHaveTextAsync("0");
    }

    /// <summary>
    /// Declaring a format is what keeps the channel to one crossing: the push already
    /// carries HTML, so a handler that wants HTML never follows up with a GetHtmlAsync.
    /// </summary>
    [Fact]
    public async Task HtmlPayload_PushesSerializedHtml_WithItsFormat()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-payload-html", "pushed as html");

        // The format rides along on the value…
        await Expect(page.Locator("#payload-html-format")).ToHaveTextAsync("Html");
        // …and the payload is markup, not the plain text the default mode would send.
        await Expect(page.Locator("#payload-html-text")).ToContainTextAsync("<p");
        await Expect(page.Locator("#payload-html-text")).ToContainTextAsync("pushed as html");
    }

    /// <summary>There is no document to cache in SignalOnly mode, so the cache stays null.</summary>
    [Fact]
    public async Task SignalOnlyPayload_LeavesLastContentNull()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-signal", "not shipped");
        await Expect(page.Locator("#signal-count")).Not.ToHaveTextAsync("0");

        await page.ClickAsync("#btn-signal-last");
        await Expect(page.Locator("#signal-last")).ToHaveTextAsync("(null)");
    }

    /// <summary>
    /// The cheap read for hosts already on the content channel: the last pushed
    /// document — format included — with no interop call of its own.
    /// </summary>
    [Fact]
    public async Task LastContent_HoldsTheMostRecentPush()
    {
        var page = await OpenAsync();

        await TypeAsync(page, "#editor-notify", "cached text");
        await Expect(page.Locator("#notify-change")).ToHaveTextAsync("cached text");

        await page.ClickAsync("#btn-notify-last");
        await Expect(page.Locator("#notify-last")).ToHaveTextAsync("Text|cached text");
    }
}
