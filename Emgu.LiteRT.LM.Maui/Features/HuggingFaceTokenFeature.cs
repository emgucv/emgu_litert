//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using Emgu.LiteRT.Util;

namespace Emgu.LiteRT.LM.Maui.Features;

/// <summary>
/// The settings' "Hugging Face" section: a token for the models whose download needs one (MedGemma 2 E4B, a gated file: the user
/// accepts Google's terms on its Hugging Face page and makes a read token at huggingface.co/settings/tokens). The token is kept in
/// SecureStorage and given to <see cref="HuggingFace.AccessToken"/>, which every model file on huggingface.co uses; it is sent to huggingface.co only. The feature has no
/// tools and no chip.
/// </summary>
public sealed class HuggingFaceTokenFeature : ChatFeature
{
    private const string TokenStorageName = "litert_lm_chat_huggingface_token";

    private Entry _tokenEntry;

    /// <inheritdoc/>
    public override string Name => "huggingface";

    /// <inheritdoc/>
    public override string Title => "Hugging Face";

    /// <inheritdoc/>
    public override bool PersistEnabled => false;

    /// <inheritdoc/>
    public override string SettingsGroup => Emgu.LiteRT.LM.Chat.SettingsGroups.ModelsAndServers;

    /// <inheritdoc/>
    public override void OnAttached(IChatPageHost host)
    {
        base.OnAttached(host);
        _ = LoadTokenAsync();
    }

    private async Task LoadTokenAsync()
    {
        string token = string.Empty;
        try { token = await SecureStorage.Default.GetAsync(TokenStorageName) ?? string.Empty; }
        catch (Exception) { }
        MainThread.BeginInvokeOnMainThread(() =>
        {
            HuggingFace.AccessToken = token.Length == 0 ? null : token;
            if (_tokenEntry != null)
                _tokenEntry.Text = token;
        });
    }

    private async Task SaveTokenAsync()
    {
        string token = _tokenEntry.Text?.Trim() ?? string.Empty;
        string current = HuggingFace.AccessToken ?? string.Empty;
        if (token == current)
            return;
        HuggingFace.AccessToken = token.Length == 0 ? null : token;
        try
        {
            if (token.Length > 0) await SecureStorage.Default.SetAsync(TokenStorageName, token);
            else SecureStorage.Default.Remove(TokenStorageName);
        }
        catch (Exception) { }
    }

    /// <inheritdoc/>
    /// <returns>The "Hugging Face" section, with the access token's entry</returns>
    public override View BuildSettingsSection()
    {
        _tokenEntry = new Entry
        {
            Text = HuggingFace.AccessToken ?? string.Empty,
            Placeholder = "Token (read access, from huggingface.co/settings/tokens)",
            IsPassword = true,
            FontSize = 14
        };
        _tokenEntry.Completed += (s, e) => _ = SaveTokenAsync();
        _tokenEntry.Unfocused += (s, e) => _ = SaveTokenAsync();
        return new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                ChatPage.SectionTitle("Hugging Face"),
                ChatPage.Note("MedGemma 2 E4B is a gated download: open its page on huggingface.co (litert-community/medgemma-2-e4b-it-litert-lm), " +
                    "accept Google's terms for it, make a token with read access, and enter it here. It is kept on this device and sent " +
                    "to huggingface.co only, to download the model. MedGemma is not for clinical use."),
                _tokenEntry
            }
        };
    }
}
