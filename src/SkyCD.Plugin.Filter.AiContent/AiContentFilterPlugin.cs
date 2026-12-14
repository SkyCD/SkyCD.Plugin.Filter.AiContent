using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Filter.AiContent.Localization;
using SkyCD.Plugin.Filter.AiContent.Models;
using SkyCD.Plugin.Filter.AiContent.ViewModels;
using SkyCD.Plugin.Filter.AiContent.Views;
using SkyCD.SDK.Capabilities.ArtificialIntelligence;
using SkyCD.SDK.Capabilities.ContentFiltering;
using SkyCD.SDK.Capabilities.Configuration;
using SkyCD.SDK.Localization;
using SkyCD.UI.Localization;

namespace SkyCD.Plugin.Filter.AiContent;

/// <summary>
/// Excludes files by content with a user prompt evaluated by the installed AI backend
/// (<c>SkyCD.Plugin.Ai.Description</c> or <c>SkyCD.Plugin.Ai.Provider</c>). The prompt editor
/// lives on its own page under the Scan exclusions group. An empty prompt or any backend
/// failure fails open so files are never lost to the filter.
/// </summary>
public sealed class AiContentFilterPlugin : IContentFilterCapability,
    IAIServiceConsumer,
    IPluginSettingsConsumer,
    IPluginConfigurationCapability
{
    private readonly ITranslationProvider text;

    public AiContentFilterPlugin(ITranslationProvider? translations = null, ITranslationRegistry? registry = null)
    {
        text = translations ?? new ScopedTranslationProvider(AiContentFilterKeys.Text);
        registry?.RegisterCatalog(Catalogs);
    }


    internal const string ConfigurationId = "aicontent-filter";

    private readonly object gate = new();
    private IArtifactIntelligentServicesProvider? aiText;
    private AiContentFilterSettings settings = new();

    /// <inheritdoc />
    public void InitializeAIServices(IArtifactIntelligentServicesProvider api) =>
        UpdateState(api ?? throw new ArgumentNullException(nameof(api)), null);

    /// <inheritdoc />
    public void ApplySettings(IReadOnlyDictionary<string, string?> values) =>
        UpdateState(null, AiContentFilterSettings.FromSettings(values));

    /// <inheritdoc />
    public IReadOnlyList<PluginConfigurationDescriptor> Configurations =>
    [
        new(ConfigurationId,
            text.Get(AiContentFilterKeys.PageTitle),
            LocalizationService.Current.Get(HostTextKeys.ScanExclusions),
            10)
    ];

    private static readonly EmbeddedTranslationCatalog Catalogs =
        new(typeof(AiContentFilterPlugin).Assembly, "SkyCD.Plugin.Filter.AiContent.Translations.");

    /// <inheritdoc />
    public Task<PluginConfigurationPage> CreatePageAsync(
        PluginConfigurationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<AiContentFilterTargetChoice> targets;
        lock (gate)
        {
            targets = ListTargets(aiText);
        }

        var viewModel = new AiContentFilterPageViewModel();
        viewModel.Load(request.CurrentSettings, targets);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new PluginConfigurationPage(
            () => new AiContentFilterPageView { DataContext = viewModel },
            token =>
            {
                token.ThrowIfCancellationRequested();
                var accepted = viewModel.ToSettings();
                UpdateState(null, AiContentFilterSettings.FromSettings(accepted));
                return Task.FromResult(new PluginConfigurationResult
                {
                    Success = true,
                    Settings = accepted
                });
            }));
    }

    /// <inheritdoc />
    public async Task<bool> ShouldExcludeAsync(
        string fileName,
        string? fullPath,
        long size,
        string mimeType,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        cancellationToken.ThrowIfCancellationRequested();

        IArtifactIntelligentServicesProvider? api;
        string prompt;
        string preferredTargetId;
        lock (gate)
        {
            api = aiText;
            prompt = settings.Prompt;
            preferredTargetId = settings.TargetId;
        }

        if (!AiContentFilterEvaluator.IsPromptActive(prompt))
        {
            return false;
        }

        if (api is null)
        {
            return false;
        }

        IReadOnlyList<IAIService> targets;
        try
        {
            targets = api.AvailableAIServiceProviders;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }

        if (targets.Count == 0)
        {
            return false;
        }

        var target = targets.FirstOrDefault(candidate =>
                string.Equals(candidate.Id, preferredTargetId, StringComparison.OrdinalIgnoreCase))
            ?? targets[0];

        var input = AiContentFilterEvaluator.BuildInput(
            fileName,
            size,
            mimeType,
            AiContentFilterEvaluator.ReadTextHead(fullPath));

        string response;
        try
        {
            response = (await target.AskAsync(input, AiContentFilterEvaluator.BuildInstructions(prompt),
                cancellationToken: cancellationToken).ConfigureAwait(false)).Text;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return false;
        }

        return AiContentFilterEvaluator.TryParseVerdict(response, out var exclude) && exclude;
    }

    private static IReadOnlyList<AiContentFilterTargetChoice> ListTargets(IArtifactIntelligentServicesProvider? api)
    {
        if (api is null)
        {
            return [];
        }

        try
        {
            return api.AvailableAIServiceProviders
                .Select(static target => new AiContentFilterTargetChoice(target.Id, target.Name))
                .ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private void UpdateState(IArtifactIntelligentServicesProvider? api, AiContentFilterSettings? updatedSettings)
    {
        lock (gate)
        {
            if (api is not null)
            {
                aiText = api;
            }

            if (updatedSettings is not null)
            {
                settings = updatedSettings;
            }
        }
    }
}
