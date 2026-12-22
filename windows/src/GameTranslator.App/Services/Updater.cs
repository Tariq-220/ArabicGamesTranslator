// SPDX-License-Identifier: AGPL-3.0-only
using GameTranslator.Shell;

namespace GameTranslator.App.Services;

/// <summary>Legacy update route is disabled. The signed Dex UI is the only updater.</summary>
internal sealed class Updater : IUpdater
{
    public bool CanUpdateItself => false;
    public Uri DownloadPage { get; } = new("https://github.com/Tariq-220/ArabicGamesTranslator/releases");
    public Task<string?> CheckAsync()=>Task.FromResult<string?>(null);
    public Task InstallAsync(IProgress<double> progress)=>throw new NotSupportedException("Use signed Dex updates.");
}
