using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Tests.Integration;

/// <summary>
/// Documents bigger than the Blazor Server hub's default 32 KB message limit: reads and
/// pushes must stream, and <c>MaxContentBytes</c> must bound both.
/// </summary>
public class LargeContentTests : HarnessTestBase
{
    private const string Marker = "END-OF-DOCUMENT";

    // Multi-byte UTF-8 the harness puts in every paragraph; it must survive the stream.
    private const string NonAscii = "漢字 😀";

    // Longer than this in any format: about 200 KB of paragraphs.
    private static readonly Regex LargeLength = new(@"^\d{6,}$");

    public LargeContentTests(HarnessFixture fx) : base(fx) { }

    protected override string Route => "harness/large-content";

    protected override string ReadySelector =>
        "#editor-capped[data-lexical-editor='true']";

    [Theory]
    [InlineData("Text")]
    [InlineData("Html")]
    [InlineData("Markdown")]
    [InlineData("EditorStateJson")]
    public async Task Read_ReturnsTheWholeDocument(string format)
    {
        var page = await OpenAsync();
        await LoadLargeAsync(page);

        await page.ClickAsync($"#btn-large-read-{format}");

        await Expect(page.Locator("#large-read")).ToHaveTextAsync(format);
        await Expect(page.Locator("#large-read-length")).ToHaveTextAsync(LargeLength);
        await Expect(page.Locator("#large-read-end")).ToContainTextAsync(Marker);
        await Expect(page.Locator("#large-read-end")).ToContainTextAsync(NonAscii);
    }

    [Fact]
    public async Task Read_OfAnEmptyDocument_ReturnsEmpty()
    {
        var page = await OpenAsync();

        await page.ClickAsync("#btn-capped-read-Text");

        await Expect(page.Locator("#capped-read")).ToHaveTextAsync("Text: 0");
    }

    [Fact]
    public async Task Typing_PushesTheWholeDocument_AndTheConnectionSurvives()
    {
        var page = await OpenAsync();
        await LoadLargeAsync(page);

        await TypeAtStartAsync(page, "Z");

        await Expect(page.Locator("#large-push-start")).ToContainTextAsync("ZParagraph 0");
        await Expect(page.Locator("#large-push-length")).ToHaveTextAsync(LargeLength);
        await Expect(page.Locator("#large-push-end")).ToContainTextAsync(Marker);
        await Expect(page.Locator("#large-push-end")).ToContainTextAsync(NonAscii);
        await Expect(page.Locator("#large-last-matches")).ToHaveTextAsync("True");

        await TypeAtStartAsync(page, "Y");

        await Expect(page.Locator("#large-push-start")).ToContainTextAsync("YZParagraph 0");
        await Expect(page.Locator("#components-reconnect-modal")).ToBeHiddenAsync();
    }

    [Theory]
    [InlineData("Text")]
    [InlineData("Html")]
    [InlineData("Markdown")]
    [InlineData("EditorStateJson")]
    public async Task Read_OverTheCap_Throws(string format)
    {
        var page = await OpenAsync();
        await page.ClickAsync("#btn-capped-big");
        await Expect(page.Locator("#editor-capped")).ToContainTextAsync("xxx");

        await page.ClickAsync($"#btn-capped-read-{format}");

        await Expect(page.Locator("#capped-read")).ToHaveTextAsync($"{format}: too large, cap 1024");
    }

    [Fact]
    public async Task Push_OverTheCap_ArrivesAsAnEmptySignal_AndKeepsLastContent()
    {
        var page = await OpenAsync();
        await page.ClickAsync("#btn-capped-small");
        await Expect(page.Locator("#capped-push-count")).ToHaveTextAsync("1");
        await Expect(page.Locator("#capped-push-length")).ToHaveTextAsync("4");

        await page.ClickAsync("#btn-capped-big");

        await Expect(page.Locator("#capped-push-count")).ToHaveTextAsync("2");
        await Expect(page.Locator("#capped-push-length")).ToHaveTextAsync("0");
        await Expect(page.Locator("#capped-last-length")).ToHaveTextAsync("4");
    }

    [Fact]
    public async Task RaisingTheCap_AfterStart_ReachesThePush()
    {
        var page = await OpenAsync();
        await page.ClickAsync("#btn-capped-raise");

        await page.ClickAsync("#btn-capped-big");

        await Expect(page.Locator("#capped-push-length")).ToHaveTextAsync("3000");
        await Expect(page.Locator("#capped-last-length")).ToHaveTextAsync("3000");
    }

    private static async Task LoadLargeAsync(IPage page)
    {
        await page.ClickAsync("#btn-large-load");
        await Expect(page.Locator("#large-loaded")).ToHaveTextAsync("True");
        await Expect(page.Locator("#editor-large")).ToContainTextAsync(Marker);
    }

    private static async Task TypeAtStartAsync(IPage page, string text)
    {
        await page.Locator("#editor-large p").First.ClickAsync();
        await page.Keyboard.PressAsync("Control+Home");
        await page.Keyboard.TypeAsync(text);
    }
}
