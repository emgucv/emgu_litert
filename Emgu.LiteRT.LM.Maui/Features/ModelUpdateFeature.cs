//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.LM.Chat;
using Emgu.LiteRT.LM.Models;
using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Maui.Features;

/// <summary>
/// Offers the new version of a model's file when the device has an older one that still works
/// (<see cref="LanguageModel.PreviousModelFiles"/>, e.g. Gemma 4's file of before 2026-12-14): a prompt once the model has loaded
/// ("A new version of Gemma 4 E4B is available, 3.5 GB: what changed"), only on Wi-Fi, and a settings section that updates at
/// any time. The old file keeps working until the new one is downloaded and verified; then the caches made for the old one
/// are deleted. "Not now" is remembered for that version of the file (the prompt comes back with the next one). The feature
/// has no tools and no chip.
/// </summary>
public sealed class ModelUpdateFeature : ChatFeature
{
    private const string DeclinedKey = "model_update_declined";

    private Label _statusLabel;
    private Button _updateButton;
    private bool _updating;
    private string _promptedFor;

    /// <inheritdoc/>
    public override string Name => "modelupdate";

    /// <inheritdoc/>
    public override string Title => "Model updates";

    /// <inheritdoc/>
    public override bool PersistEnabled => false;

    /// <inheritdoc/>
    public override string SettingsGroup => Emgu.LiteRT.LM.Chat.SettingsGroups.ModelsAndServers;

    /// <inheritdoc/>
    public override void OnModelChanged(ChatModelOption model)
    {
        _promptedFor = null;
        MainThread.BeginInvokeOnMainThread(RefreshSettings);
        _ = CheckAsync();
    }

    /// <inheritdoc/>
    public override void OnAppearing()
    {
        RefreshSettings();
        _ = CheckAsync();
    }

    // The prompt, once the model has loaded (the user is not interrupted while it loads), on Wi-Fi, for a version not declined.
    private async Task CheckAsync()
    {
        try
        {
            ModelLoadState state = Host?.ModelLoad;
            if (state == null || !state.IsUpdateAvailable || _updating)
                return;
            // Let a load in progress finish first.
            await state.PendingLoad;
            await Task.Delay(500);
            if (Host == null || !ReferenceEquals(Host.ModelLoad, state) || !state.IsUpdateAvailable || !state.IsReady || _updating || Host.IsBusy)
                return;
            string version = state.UpdateFile.Sha256Hash;
            if (_promptedFor == version || Host.Settings.Get(DeclinedKey + "_" + Host.Model.Id, string.Empty) == version || !OnWiFi())
                return;
            _promptedFor = version;
            bool yes = await MainThread.InvokeOnMainThreadAsync(() => Host.AskAsync(
                "Update " + Host.Model.DisplayName + "?", Describe(state, true), "Update", "Not now"));
            if (yes)
                await UpdateAsync(state);
            else
                Host.Settings.Set(DeclinedKey + "_" + Host.Model.Id, version);
        }
        catch (Exception)
        {
            // An update prompt never breaks the chat.
        }
    }

    private string Describe(ModelLoadState state, bool prompt)
    {
        string name = Host.Model?.DisplayName ?? "The model";
        long size = Host.Model?.DownloadSize ?? 0;
        string text = "A new version of " + name + " is available" + (size > 0 ? " (" + FormatSize(size) + ")" : string.Empty) + ".";
        string notes = state.Model.UpdateNotes;
        if (!string.IsNullOrEmpty(notes))
            text += "\n\n" + notes;
        text += "\n\nThe version on this device keeps working until the new one is downloaded and checked; then the files made for the old one are deleted. The chat is not available while it downloads.";
        return text;
    }

    private async Task UpdateAsync(ModelLoadState current)
    {
        if (_updating || Host == null)
            return;
        _updating = true;
        RefreshSettings();
        try
        {
            string name = Host.Model.DisplayName;
            await Host.RunReloadAsync(async () =>
            {
                // The engine first: a file in use can't be replaced (Windows), and the engine's memory is free for the download.
                await Host.ReleaseModelAsync();
                ModelLoadState state = Host.ModelLoad;
                if (state == null || !state.IsUpdateAvailable)
                    return;
                bool loaded = await state.UpdateAsync();
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    Host.RefreshModelList();
                    Host.AddNotice(loaded ? name + " was updated to its new version."
                        : state.HasError ? name + " was not updated: " + state.Error : name + " was not updated; the old version stays.");
                });
            });
        }
        finally
        {
            _updating = false;
            MainThread.BeginInvokeOnMainThread(RefreshSettings);
        }
    }

    /// <inheritdoc/>
    /// <returns>The "Model updates" section, with the status and the "Update now" button</returns>
    public override View BuildSettingsSection()
    {
        _statusLabel = new Label { FontSize = 14 };
        _updateButton = new Button { Text = "Update now", HorizontalOptions = LayoutOptions.Start };
        _updateButton.Clicked += async (s, e) =>
        {
            ModelLoadState state = Host?.ModelLoad;
            if (state == null || !state.IsUpdateAvailable || _updating)
                return;
            string message = Describe(state, false) + (OnWiFi() ? string.Empty : "\n\nThis device is not on Wi-Fi: the download uses mobile data.");
            if (await Host.AskAsync("Update " + Host.Model.DisplayName + "?", message, "Update", "Not now"))
                await UpdateAsync(state);
        };
        RefreshSettings();
        return new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                ChatPage.SectionTitle("Model updates"),
                ChatPage.Note("When the device has an older version of the chat model's file (Gemma 4's, before Google's update of 2026-12-14), it keeps working and this offers the new one. The download goes over Wi-Fi unless you start it here."),
                _statusLabel,
                _updateButton
            }
        };
    }

    private void RefreshSettings()
    {
        if (_statusLabel == null || Host == null)
            return;
        ModelLoadState state = Host.ModelLoad;
        bool available = state != null && state.IsUpdateAvailable && !_updating;
        _statusLabel.Text = _updating ? "Updating " + Host.Model?.DisplayName + "..."
            : available ? "A new version of " + Host.Model?.DisplayName + " is available."
            : state == null ? "This model is not a file on the device."
            : Host.Model?.DisplayName + " is up to date (or not downloaded yet).";
        _updateButton.IsVisible = available;
    }

    private static bool OnWiFi()
    {
        try
        {
            IEnumerable<ConnectionProfile> profiles = Connectivity.Current.ConnectionProfiles;
            return profiles.Contains(ConnectionProfile.WiFi) || profiles.Contains(ConnectionProfile.Ethernet);
        }
        catch (Exception)
        {
            return true;
        }
    }

    // Decimal, as the model list's "~2.5 GB download" and the hub say it (the catalog's size is bytes: 2367 MiB of the 2.48 GB file).
    private static string FormatSize(long bytes)
    {
        if (bytes >= 1_000_000_000L)
            return string.Format("{0:0.0} GB", bytes / 1e9);
        return string.Format("{0:0} MB", bytes / 1e6);
    }
}
