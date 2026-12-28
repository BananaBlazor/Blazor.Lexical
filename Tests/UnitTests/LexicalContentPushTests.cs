using System.Text;
using Blazor.Lexical;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Tests.UnitTests;

/// <summary>
/// The .NET half of the content push, driven through its interop entry points: ordering
/// between inline and streamed pushes, and the size cap. The browser half is covered by
/// Tests.Integration's <c>LargeContentTests</c>.
/// </summary>
public class LexicalContentPushTests
{
    private readonly List<LexicalContent> _received = [];
    private readonly LexicalEditor _editor;

    public LexicalContentPushTests() => _editor = CreateEditor();

    [Fact]
    public async Task StreamedPush_DeliversTheDocument_AndReleasesTheReference()
    {
        var stream = new FakeStreamReference("héllo 😀");

        await _editor.OnContentChangedStreamInternal(1, stream);

        Assert.Equal(LexicalContent.FromText("héllo 😀"), Assert.Single(_received));
        Assert.Equal(_received[0], _editor.LastContent);
        Assert.True(stream.Disposed);
    }

    [Fact]
    public async Task StreamedPush_FinishingAfterANewerInlineOne_IsDropped()
    {
        var gate = new TaskCompletionSource();
        var slow = new FakeStreamReference("old", gate.Task);
        var pending = _editor.OnContentChangedStreamInternal(1, slow);

        await _editor.OnContentChangedInternal(2, "new");
        gate.SetResult();
        await pending;

        Assert.Equal(LexicalContent.FromText("new"), Assert.Single(_received));
        Assert.Equal("new", _editor.LastContent?.Text);
        Assert.True(slow.Disposed);
    }

    [Fact]
    public async Task StreamedPush_OlderThanADeliveredOne_IsNeverRead()
    {
        await _editor.OnContentChangedInternal(2, "new");
        var stale = new FakeStreamReference("old");

        await _editor.OnContentChangedStreamInternal(1, stale);

        Assert.Single(_received);
        Assert.False(stale.Opened);
        Assert.True(stale.Disposed);
    }

    [Fact]
    public async Task StreamedPush_OverTheCap_BecomesTheEmptySignal_WithoutBeingRead()
    {
        await _editor.OnContentChangedInternal(1, "kept");
        var stream = new FakeStreamReference(new string('x', 101));

        await _editor.OnContentChangedStreamInternal(2, stream);

        Assert.Equal(string.Empty, _received[^1].Text);
        Assert.Equal("kept", _editor.LastContent?.Text);
        Assert.False(stream.Opened);
        Assert.True(stream.Disposed);
    }

    [Fact]
    public async Task StreamedPush_WhoseReadFails_BecomesTheEmptySignal()
    {
        await _editor.OnContentChangedInternal(1, "kept");
        var failing = new FakeStreamReference("lost", Task.FromException(new TimeoutException()));

        await _editor.OnContentChangedStreamInternal(2, failing);

        Assert.Equal(string.Empty, _received[^1].Text);
        Assert.Equal("kept", _editor.LastContent?.Text);
        Assert.True(failing.Disposed);
    }

    [Fact]
    public async Task StreamedPush_FinishingAfterDisposal_RaisesNothing()
    {
        var gate = new TaskCompletionSource();
        var pending = _editor.OnContentChangedStreamInternal(1, new FakeStreamReference("late", gate.Task));

        await _editor.DisposeAsync();
        gate.SetResult();
        await pending;

        Assert.Empty(_received);
    }

    [Fact]
    public void TooLargeException_CarriesBothSizes()
    {
        var error = new LexicalContentTooLargeException(2048, 1024);

        Assert.Equal(2048, error.ContentBytes);
        Assert.Equal(1024, error.MaxContentBytes);
        Assert.Contains("2048", error.Message);
        Assert.Contains("1024", error.Message);
        Assert.IsAssignableFrom<InvalidOperationException>(error);
    }

#pragma warning disable BL0005 // No renderer here, so parameters are set directly.
    private LexicalEditor CreateEditor() => new()
    {
        MaxContentBytes = 100,
        OnContentChanged = EventCallback.Factory.Create<LexicalContent>(this, _received.Add),
    };
#pragma warning restore BL0005

    private sealed class FakeStreamReference(string text, Task? gate = null) : IJSStreamReference
    {
        private readonly byte[] _bytes = Encoding.UTF8.GetBytes(text);

        public long Length => _bytes.Length;

        public bool Opened { get; private set; }

        public bool Disposed { get; private set; }

        public async ValueTask<Stream> OpenReadStreamAsync(
            long maxAllowedSize = 512000, CancellationToken cancellationToken = default)
        {
            Opened = true;
            await (gate ?? Task.CompletedTask);
            return new MemoryStream(_bytes);
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
