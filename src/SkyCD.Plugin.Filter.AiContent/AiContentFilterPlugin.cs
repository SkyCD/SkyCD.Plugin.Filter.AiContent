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
using SkyCD.SDK.Services;
using SkyCD.SDK.Collections;

namespace SkyCD.Plugin.Filter.AiContent;

/// <summary>
/// Excludes files by content with a user prompt evaluated by the installed AI backend
/// (<c>SkyCD.Plugin.Ai.Description</c> or <c>SkyCD.Plugin.Ai.Provider</c>). The prompt editor
/// lives on its own page under the Scan exclusions group. An empty prompt or any backend
/// failure fails open so files are never lost to the filter.
/// </summary>
public sealed class AiContentFilterPlugin : IContentFilterCapability,
    IDisposable,
    IPluginConfigurationCapability
{
    private readonly ITranslationService? text;

    private string GetText(string key) => text?.Get(key) ?? AiContentFilterKeys.Text.Get(key);


    public AiContentFilterPlugin(ITranslationService? translations = null,
        IArtifactIntelligentService? aiText = null, IPluginDatabaseService? database = null, IUserInterfaceService? userInterface = null)
    {
        text = translations;
        translations?.RegisterCatalog(Catalogs);
        this.aiText = aiText;
        if (database is not null)
        {
            storedSettings = database.GetSettingsCollection<AiContentFilterSettings, string>();
            OnSettingsChanged(this, storedSettings.Get());
            storedSettings.Changed += OnSettingsChanged;
        }
        ConfigurationPages = storedSettings is null ? new Dictionary<string, IPluginConfigurationPage>() :
            new Dictionary<string, IPluginConfigurationPage> { [ConfigurationId] = new OptionsPage(this, storedSettings, userInterface) };
    }


    internal const string ConfigurationId = "aicontent-filter";

    private readonly IArtifactIntelligentService? aiText;
    private volatile AiContentFilterSettings settings = new();
    private readonly IPluginSettingsCollection<AiContentFilterSettings, string>? storedSettings;

    /// <inheritdoc />
    public void ApplySettings(IReadOnlyDictionary<string, string?> values) =>
        settings = AiContentFilterSettings.FromSettings(values);

    public IReadOnlyDictionary<string, IPluginConfigurationPage> ConfigurationPages { get; }

    private static readonly EmbeddedTranslationCatalog Catalogs =
        new(typeof(AiContentFilterPlugin).Assembly, "SkyCD.Plugin.Filter.AiContent.Translations.");

    private void OnSettingsChanged(object? sender, AiContentFilterSettings value) => settings = value;
    public void Dispose()
    {
        if (storedSettings is not null) storedSettings.Changed -= OnSettingsChanged;
    }

    private sealed class OptionsPage(AiContentFilterPlugin plugin, IPluginSettingsCollection<AiContentFilterSettings, string> storage,
        IUserInterfaceService? userInterface) : IPluginConfigurationPage
    {
        public string Title => plugin.GetText(AiContentFilterKeys.PageTitle);
        public string Group => LocalizationService.Current.Get(HostTextKeys.ScanExclusions);
        public int Order => 10;
        public Task OpenAsync(CancellationToken cancellationToken = default) =>
            userInterface?.AvailableConfigurationPages.TryGetValue($"plugin:skycd.filter-aicontent/{ConfigurationId}", out var page) == true
                ? page.OpenAsync(cancellationToken) : Task.CompletedTask;
        public Task<IPluginConfigurationPageInstance> CreatePageAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var viewModel = new AiContentFilterPageViewModel();
            viewModel.Load(storage.Get().ToSettings(), ListTargets(plugin.aiText));
            return Task.FromResult<IPluginConfigurationPageInstance>(new Instance(storage, viewModel));
        }
    }

    private sealed class Instance(IPluginSettingsCollection<AiContentFilterSettings, string> storage,
        AiContentFilterPageViewModel viewModel) : IPluginConfigurationPageInstance
    {
        private AiContentFilterSettings saved = AiContentFilterSettings.FromSettings(viewModel.ToSettings());
        private AiContentFilterPageView? view;
        public object Content => view ??= new AiContentFilterPageView { DataContext = viewModel };
        public bool IsChanged => saved != AiContentFilterSettings.FromSettings(viewModel.ToSettings());
        public Task<bool> ValidateAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(true);
        }
        public Task CommitAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = AiContentFilterSettings.FromSettings(viewModel.ToSettings());
            if (saved != current)
            {
                storage.Save(current);
                saved = current;
            }
            return Task.CompletedTask;
        }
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

        var currentSettings = settings;
        var api = aiText;
        var prompt = currentSettings.Prompt;
        var preferredTargetId = currentSettings.TargetId;

        if (!AiContentFilterEvaluator.IsPromptActive(prompt))
        {
            return false;
        }

        if (api is null)
        {
            return false;
        }

        IReadOnlyDictionary<string, IArtificialIntelligenceService> targets;
        try
        {
            targets = api.AvailableServices;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }

        if (targets.Count == 0)
        {
            return false;
        }

        var targetId = targets.Keys.FirstOrDefault(id =>
            string.Equals(id, preferredTargetId, StringComparison.OrdinalIgnoreCase)) ?? targets.Keys.First();

        var input = AiContentFilterEvaluator.BuildInput(
            fileName,
            size,
            mimeType,
            AiContentFilterEvaluator.ReadTextHead(fullPath));

        string response;
        try
        {
            response = (await api.AskAsync(targetId, input, AiContentFilterEvaluator.BuildInstructions(prompt),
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

    private static IReadOnlyList<AiContentFilterTargetChoice> ListTargets(IArtifactIntelligentService? api)
    {
        if (api is null)
        {
            return [];
        }

        try
        {
            return api.AvailableServices
                .Select(static target => new AiContentFilterTargetChoice(target.Key, target.Value.Name))
                .ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }
}
