using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.SDK.ArtificialIntelligence;
using SkyCD.SDK.ArtificialIntelligence.Models;
using Xunit;

namespace SkyCD.Plugin.Filter.AiContent.Tests;

public class AiContentFilterPluginTests
{
    private static AiContentFilterPlugin ConfiguredPlugin(FakeAiTextApi api, string prompt = "Exclude screenshots", string targetId = "first")
    {
        var plugin = new AiContentFilterPlugin(aiText: api);
        plugin.ApplySettings(new Dictionary<string, string?>
        {
            ["Prompt"] = prompt,
            ["TargetId"] = targetId
        });
        return plugin;
    }

    [Fact]
    public async Task ShouldExcludeAsync_EmptyPrompt_IncludesWithoutCallingBackend()
    {
        var api = new FakeAiTextApi(_ => Task.FromResult("EXCLUDE"));
        var plugin = ConfiguredPlugin(api, prompt: "  ");

        var result = await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png");

        Assert.False(result);
        Assert.False(api.Called);
    }

    [Fact]
    public async Task ShouldExcludeAsync_NoBackend_Includes()
    {
        var plugin = new AiContentFilterPlugin();
        plugin.ApplySettings(new Dictionary<string, string?> { ["Prompt"] = "Exclude screenshots" });

        var result = await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png");

        Assert.False(result);
    }

    [Fact]
    public async Task ShouldExcludeAsync_ExcludeVerdict_Excludes()
    {
        var api = new FakeAiTextApi(_ => Task.FromResult("EXCLUDE"));
        var plugin = ConfiguredPlugin(api);

        var result = await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png");

        Assert.True(result);
    }

    [Fact]
    public async Task ShouldExcludeAsync_IncludeVerdict_Includes()
    {
        var api = new FakeAiTextApi(_ => Task.FromResult("include this one"));
        var plugin = ConfiguredPlugin(api);

        var result = await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png");

        Assert.False(result);
    }

    [Fact]
    public async Task ShouldExcludeAsync_UnrecognizedVerdict_FailsOpen()
    {
        var api = new FakeAiTextApi(_ => Task.FromResult("maybe later"));
        var plugin = ConfiguredPlugin(api);

        var result = await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png");

        Assert.False(result);
    }

    [Fact]
    public async Task ShouldExcludeAsync_BackendError_FailsOpen()
    {
        var api = new FakeAiTextApi(_ => Task.FromException<string>(new InvalidOperationException("down")));
        var plugin = ConfiguredPlugin(api);

        var result = await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png");

        Assert.False(result);
    }

    [Fact]
    public async Task ShouldExcludeAsync_UnknownTarget_FallsBackToFirst()
    {
        var api = new FakeAiTextApi(_ => Task.FromResult("INCLUDE"));
        var plugin = ConfiguredPlugin(api, targetId: "missing");

        var result = await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png");

        Assert.False(result);
        Assert.Equal("first", api.LastTargetId);
    }

    [Fact]
    public async Task ShouldExcludeAsync_CancelledToken_Propagates()
    {
        var api = new FakeAiTextApi(_ => Task.FromResult("EXCLUDE"));
        var plugin = ConfiguredPlugin(api);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png", new CancellationToken(canceled: true)));
        Assert.False(api.Called);
    }

    [Fact]
    public async Task ShouldExcludeAsync_NoTargets_IncludesWithoutCallingBackend()
    {
        var api = new FakeAiTextApi(false, _ => Task.FromResult("EXCLUDE"));
        var plugin = ConfiguredPlugin(api);

        Assert.False(await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png"));
        Assert.False(api.Called);
    }

    [Fact]
    public async Task ConfigurationRoundTrip_PersistsPromptAndTarget()
    {
        var database = new SkyCD.TestSupport.InMemoryPluginSettingsStorage();
        var storage = database.GetSettingsCollection<SkyCD.Plugin.Filter.AiContent.Models.AiContentFilterSettings, string>();
        storage.Save(new SkyCD.Plugin.Filter.AiContent.Models.AiContentFilterSettings { Prompt = "Exclude screenshots", TargetId = "first" });
        using var plugin = new AiContentFilterPlugin(aiText: new FakeAiTextApi(_ => Task.FromResult("EXCLUDE")), database: database);
        using var page = await Assert.Single(plugin.ConfigurationPages).Value.CreatePageAsync();
        Assert.True(await page.ValidateAsync(CancellationToken.None));
        await page.CommitAsync(CancellationToken.None);
        Assert.Equal("Exclude screenshots", storage.Get().Prompt);
        Assert.Equal("first", storage.Get().TargetId);
        Assert.True(await plugin.ShouldExcludeAsync("photo.png", null, 12, "image/png"));
    }

    private sealed class FakeAiTextApi(bool configured, Func<string, Task<string>> generate)
        : IArtifactIntelligentService, IArtificialIntelligenceService
    {
        public FakeAiTextApi(Func<string, Task<string>> generate) : this(true, generate)
        {
        }

        public bool Called { get; private set; }

        public string? LastTargetId { get; private set; }

        public IReadOnlyDictionary<string, IArtificialIntelligenceService> AvailableServices => configured
            ? new Dictionary<string, IArtificialIntelligenceService> { [Id] = this }
            : new Dictionary<string, IArtificialIntelligenceService>();

        public string Id => "first";
        public string Name => "First target";
        public string Model => "test";
        public AIReasoningLevel Reasoning => AIReasoningLevel.None;
        public bool? IsThinking => null;
        public long ContextWindow => 0;
        public byte[] Icon => [];
        public string ProcessingLocation => "local-inference";
        public IReadOnlyList<string> AttachmentMediaTypes => [];

        public Task<AIResponse> AskAsync(string text, string? instructions = null, AttachedFile[]? files = null,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The filter must route requests through the injected catalog.");

        public async Task<AIResponse> AskAsync(string aiServiceId, string text, string? instructions = null,
            AttachedFile[]? files = null, CancellationToken cancellationToken = default)
        {
            Called = true;
            LastTargetId = aiServiceId;
            return new(await generate(text));
        }
    }
}
