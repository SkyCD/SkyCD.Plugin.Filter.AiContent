[![License](https://img.shields.io/github/license/SkyCD/SkyCD.Plugin.Filter.AiContent?style=flat-square)](LICENSE)
[![Latest release](https://img.shields.io/github/v/release/SkyCD/SkyCD.Plugin.Filter.AiContent?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Filter.AiContent/releases)
[![Build status](https://img.shields.io/github/actions/workflow/status/SkyCD/SkyCD.Plugin.Filter.AiContent/nuget.yml?branch=main&style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Filter.AiContent/actions/workflows/nuget.yml?branch=main)
[![Downloads](https://img.shields.io/github/downloads/SkyCD/SkyCD.Plugin.Filter.AiContent/total?style=flat-square)](https://github.com/SkyCD/SkyCD.Plugin.Filter.AiContent/releases)
[![SkyCD v3.0+](https://img.shields.io/badge/SkyCD-v3.0%2B-blue?style=flat-square)](https://github.com/SkyCD/SkyCD/releases)

# AI Content Filter

The built-in scan exclusion rules in SkyCD judge files by their names and attributes. This plugin
adds a rule written as a sentence, for example "exclude screenshots, thumbnails and empty
placeholder files", and has an AI service judge every file you add against that sentence. The
service reads the file and answers yes or no, so the rule can describe the contents of a file.
Files the service rejects stay out of the catalog, and the progress window of the add operation
lists them.

![The AI filtering page in the SkyCD Options window](.github/images/SkyCD.Plugin.Filter.AiContent-options.png)

## Installation

### From the SkyCD marketplace (recommended)

1. Open SkyCD and go to **Options → Plugins**.
2. Search for "AI Content Filter" in the marketplace and choose **Install**.
3. SkyCD activates the plugin; restart is not required.

### Manual installation

1. Download the latest `SkyCD.Plugin.Filter.AiContent.<version>.nupkg` from the
   [releases page](https://github.com/SkyCD/SkyCD.Plugin.Filter.AiContent/releases).
2. A `.nupkg` file is a ZIP archive: extract it and copy the plugin files into a new folder under
   your SkyCD plugin folder (set under **Options → Plugins → Plugin folder**).
3. In **Options → Plugins**, rescan the plugin folder if SkyCD does not pick the plugin up.

The plugin judges files through an AI service, and SkyCD gets that service from a provider plugin.
Install [OpenAI-Compatible AI](https://github.com/SkyCD/SkyCD.Plugin.Ai.OpenAiCompatible) or
[ACP AI Provider](https://github.com/SkyCD/SkyCD.Plugin.Ai.Acp) and configure it on its own Options
page before you write a rule. Without one, every file is kept.

## Quick start

1. Open **Options → Scan exclusions → AI filtering**.
2. Choose a service in **AI backend**. The list holds the AI text-generation services installed in
   SkyCD and stays empty while no provider plugin is configured.
3. Write the rule in the box below the list, for example:
   `Exclude screenshots, thumbnails and any file whose text is empty.`
4. Drop files onto the box to append their names to the rule, one per line. This is a quick way to
   show the service a few examples of what you want gone.
5. Choose **Save**.
6. Add files or folders to a catalog as usual. Each file goes to the service with its name, size
   and type, plus the first 32 KiB of its content when the file is readable text; binary, missing
   or remote files are judged from those three values alone.
7. A rejected file is skipped, and the progress window reports it as excluded by a content filter.
   Kept files continue into the catalog as normal.
8. To switch the filter off, clear the rule and choose **Save** again.

## Configuration

The plugin contributes one page, **AI filtering**, in the **Scan exclusions** group of the Options
window:

- **AI backend**: the service that judges files. If the saved choice is no longer installed, the
  first service in the list takes its place.
- **Rule box**: the sentence describing what to exclude. An empty box means the filter is off.
- **Status line**: tells you which state the page is in: no AI service installed, rule empty, or
  rule active.

Saving stores the chosen service and the rule as this plugin's settings, so both come back the next
time you open the page.

## Errors keep the file

The filter never drops a file on a problem. It keeps every file when:

- no AI service is installed, or the list of services cannot be read;
- the service cannot be reached, times out or fails;
- the answer is something other than a clear yes or no.

Only a clear exclude answer removes a file from what you are adding.

## Contributing

- Report bugs and request features through [GitHub Issues](https://github.com/SkyCD/SkyCD.Plugin.Filter.AiContent/issues).
- To fix a bug or add a feature, fork the repository and open a pull request against `main`.
- Development setup: the current .NET SDK. This repository builds from the published SkyCD packages
  (`SkyCD.SDK` defines the plugin contracts), so no SkyCD host checkout is needed. Restore requires
  access to the SkyCD GitHub Packages feed with a credential that can read packages.
- Build and test: `dotnet build src/SkyCD.Plugin.Filter.AiContent -c Release` and
  `dotnet test tests/SkyCD.Plugin.Filter.AiContent.Tests -c Release`.
- Releases: tag a commit with the package version prefixed by `v`. The workflow builds the package,
  publishes it to GitHub Packages and attaches it to the GitHub Release, and the Pages workflow then
  republishes the marketplace feed.

Boost Software License 1.0. See [LICENSE](LICENSE) and
[LEGACY-NOTICES.txt](LEGACY-NOTICES.txt) for the license text and the notices from the original
SkyCD distribution.
