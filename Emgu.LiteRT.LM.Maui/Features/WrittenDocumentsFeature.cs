//----------------------------------------------------------------------------
//  Copyright (C) 2004-2027 by EMGU Corporation. All rights reserved.
//----------------------------------------------------------------------------

using System.Globalization;
using System.IO;
using Emgu.LiteRT.LM.Agents;
using Emgu.LiteRT.LM.Chat;
using Microsoft.Extensions.AI;
using Microsoft.Maui.Controls.Shapes;

namespace Emgu.LiteRT.LM.Maui.Features;

/// <summary>
/// Documents the agent writes (create_document, Emgu.LiteRT.LM.Agents' <see cref="DocumentWriter"/>: Word, PDF or Markdown
/// from the model's Markdown): a card above the reply with Open and Share. The document is kept with the reply
/// (<see cref="IChatPageHost.AddCardToReply(View, ChatSavedFile)"/>: an attachment of kind
/// <see cref="ChatWrittenDocuments.AttachmentKind"/>, the file name in the media type, "...; name=Packing list.docx"),
/// so the chats' store saves it and the card comes back when the chat is reopened (<see cref="RestoreSavedFile"/>),
/// never given back to the model. A tool group that comes when the message asks for a file,
/// with <see cref="MeetingFeature"/>'s tool when that feature is on the page (its notes are a document too).
/// </summary>
public sealed class WrittenDocumentsFeature : ChatFeature
{
    /// <summary>The kind of a reply's saved attachment that is a document it wrote.</summary>
    public const string Kind = ChatWrittenDocuments.AttachmentKind;

    private string _prompt = string.Empty;

    // The document being written in parts in the reply being written (create_document, then add_to_document), and the card
    // and file shown for its latest part, which the next part replaces.
    private readonly DocumentDraft _draft = new DocumentDraft();
    private View _shownCard;
    private ChatSavedFile _shownFile;

    /// <inheritdoc/>
    public override string Name => "written_documents";

    /// <inheritdoc/>
    public override string Title => "Writing documents";

    /// <summary>Always on (nothing to switch).</summary>
    public override bool PersistEnabled => false;

    /// <inheritdoc/>
    public override void RegisterServices(ChatFeatureServices services) => services.Add(this);

    private MeetingFeature Meetings => Host?.Services.Get<MeetingFeature>();

    /// <inheritdoc/>
    /// <returns>A completed task (the prompt is kept and the draft cleared)</returns>
    public override Task PrepareAsync(ChatMessageContext context)
    {
        _prompt = context?.Prompt ?? string.Empty;
        // A document is written in parts within one reply.
        _draft.Clear();
        _shownCard = null;
        _shownFile = null;
        return Task.CompletedTask;
    }

    private static FunctionCallContent CurrentCall() => FunctionInvokingChatClient.CurrentContext?.CallContent;

    /// <inheritdoc/>
    /// <returns>One group with the tools that create a document and add to it, and the meeting feature's tools when there is one</returns>
    public override IEnumerable<ToolGroup> ToolGroups()
    {
        yield return new ToolGroup(ChatWrittenDocuments.GroupName, ChatWrittenDocuments.GroupSummary, ChatWrittenDocuments.GroupKeywords,
            () => new AITool[] { AgentTools.CreateDocument(SaveAsync, () => _prompt, _draft, CurrentCall), AgentTools.AddToDocument(SaveAsync, _draft, CurrentCall) }.Concat(Meetings?.Tools(Host?.HandsFree == true) ?? Array.Empty<AITool>()),
            () => Meetings?.Tools(Host?.HandsFree == true).Any() == true
                ? ChatWrittenDocuments.Instructions + "\n\n" + ChatWrittenDocuments.MeetingInstructions
                : ChatWrittenDocuments.Instructions,
            // Continuing after the stub, not sent again (the default): sent again, Gemma 4 E2B made "a moving-house
            // checklist I can print" a Word document 3 times in 3, where continuing it made a PDF (2026-11-04).
            rerunAfterStub: false);
    }

    /// <summary>
    /// create_document's and add_to_document's save: the document is kept with the reply being written, with a card above
    /// it; a later part of a document written in parts replaces the card and file of the part before.
    /// </summary>
    /// <param name="document">The document</param>
    /// <param name="cancellationToken">Unused</param>
    /// <returns>What the model is told</returns>
    public Task<string> SaveAsync(GeneratedDocument document, CancellationToken cancellationToken)
    {
        return MainThread.InvokeOnMainThreadAsync(() =>
        {
            if (document.Part > 1 && _shownCard != null && Host.Conversation != null)
                foreach (ChatMessageItem item in Host.Conversation.Messages)
                    if (item.Decorations.Remove(_shownCard))
                    {
                        item.SavedFiles.Remove(_shownFile);
                        break;
                    }
            _shownCard = CreateCard(document.FileName, document.MediaType, document.Format, document.Data);
            _shownFile = new ChatSavedFile(Kind, document.MediaType + "; name=" + document.FileName, document.Data);
            Host.AddCardToReply(_shownCard, _shownFile);
            return AgentTools.DocumentCreatedResult(document);
        });
    }

    /// <summary>
    /// Show a document's card above a reply that may already be saved (e.g. meeting notes written again later) and keep the
    /// document with it, saved at once (<see cref="IChatPageHost.AddCardToSavedReplyAsync"/>).
    /// </summary>
    /// <param name="document">The document</param>
    /// <param name="reply">The reply</param>
    /// <returns>A task that completes when the card is shown and the document saved with the reply</returns>
    public Task SaveToReplyAsync(GeneratedDocument document, ChatMessageItem reply) =>
        MainThread.InvokeOnMainThreadAsync(() => Host.AddCardToSavedReplyAsync(reply,
            CreateCard(document.FileName, document.MediaType, document.Format, document.Data),
            new ChatSavedFile(Kind, document.MediaType + "; name=" + document.FileName, document.Data)));

    /// <inheritdoc/>
    /// <returns>The document's card; null for a file of another kind</returns>
    public override View RestoreSavedFile(ChatSavedFile file) => file.Kind == Kind ? SavedCard(file.MediaType, file.Data) : null;

    /// <summary>A document a saved reply wrote, for above it again when the chat is reopened: its name and type from the media type.</summary>
    /// <param name="mediaType">The saved attachment's media type, with the file name ("...; name=...")</param>
    /// <param name="data">The file</param>
    /// <returns>The document's card</returns>
    public View SavedCard(string mediaType, byte[] data)
    {
        string type = mediaType, name = "Document";
        int parameter = mediaType.IndexOf(';');
        if (parameter >= 0)
        {
            type = mediaType.Substring(0, parameter).Trim();
            string rest = mediaType.Substring(parameter + 1).Trim();
            if (rest.StartsWith("name=", StringComparison.Ordinal))
                name = rest.Substring(5);
        }
        string format = type == DocumentWriter.PdfMediaType ? "PDF" : type == DocumentWriter.MarkdownMediaType ? "Markdown" : "Word";
        return CreateCard(name, type, format, data);
    }

    private static string SizeText(long bytes) =>
        bytes < 1024 ? bytes + " bytes" : bytes < 1024 * 1024 ? (bytes / 1024.0).ToString("0", CultureInfo.InvariantCulture) + " KB"
            : (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB";

    // The card above the reply bubble (or at the end of a restored transcript).
    private View CreateCard(string fileName, string mediaType, string format, byte[] data)
    {
        Color accent = ChatResources.FindColor("ChatAccent");
        Button Action(string text, string description)
        {
            var button = new Button
            {
                Text = text,
                FontSize = 14,
                BackgroundColor = Colors.Transparent,
                TextColor = ChatResources.FindColor("ChatAccentText"),
                BorderColor = accent,
                BorderWidth = 1,
                CornerRadius = 12,
                Padding = new Thickness(16, 6),
                MinimumHeightRequest = 40
            };
            SemanticProperties.SetDescription(button, description);
            return button;
        }
        Button open = Action("Open", "Open " + fileName);
        Button share = Action("Share", "Share " + fileName);
        Label status = new Label { IsVisible = false };
        ChatResources.ApplyStyle(status, "ChatListDetailStyle");
        open.Clicked += async (_, _) =>
        {
            try
            {
                string path = await WriteDocumentFileAsync(fileName, data);
#if MACCATALYST
                // In the Mac's app for it (Pages, TextEdit...): MAUI's file opener showed iOS's "open in" sheet - AirDrop, Mail,
                // Notes - with no app that edits it, the same as Share.
                if (!await UIKit.UIApplication.SharedApplication.OpenUrlAsync(Foundation.NSUrl.FromFilename(path), new UIKit.UIApplicationOpenUrlOptions()))
                    throw new InvalidOperationException("No app can open it.");
#else
                if (!await Launcher.Default.OpenAsync(new OpenFileRequest(fileName, new ReadOnlyFile(path, mediaType))))
                    throw new InvalidOperationException("No app can open it.");
#endif
            }
            catch (Exception ex)
            {
                status.Text = "Couldn't open it: " + ex.Message;
                status.IsVisible = true;
            }
        };
        share.Clicked += async (_, _) =>
        {
            try
            {
                string path = await WriteDocumentFileAsync(fileName, data);
                await Share.Default.RequestAsync(new ShareFileRequest(fileName, new ShareFile(path, mediaType)));
            }
            catch (Exception ex)
            {
                status.Text = "Couldn't share it: " + ex.Message;
                status.IsVisible = true;
            }
        };
        var title = new Label { Text = "\U0001F4C4  " + fileName };
        ChatResources.ApplyStyle(title, "ChatListTitleStyle");
        // On the title, not the card, which would hide Open and Share from VoiceOver on iOS (see ConfirmationCard).
        SemanticProperties.SetDescription(title, "Document " + fileName);
        var detail = new Label { Text = format + " · " + SizeText(data.Length) };
        ChatResources.ApplyStyle(detail, "ChatListDetailStyle");
        var content = new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                title,
                detail,
                new HorizontalStackLayout { Spacing = 10, Margin = new Thickness(0, 6, 0, 0), Children = { open, share } },
                status
            }
        };
        var card = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(16) },
            Padding = new Thickness(14, 12),
            Margin = new Thickness(6, 2),
            MaximumWidthRequest = 420,
            HorizontalOptions = LayoutOptions.Start,
            Content = content
        };
        ChatResources.SetThemeColor(card, VisualElement.BackgroundColorProperty, "ChatSurface");
        ChatResources.SetThemeColor(card, Border.StrokeProperty, "ChatRowBorder");
        return card;
    }

    // Open and Share need a file: written to the cache, in a folder of its own so the name stays as it is.
    private static async Task<string> WriteDocumentFileAsync(string fileName, byte[] data)
    {
        string folder = System.IO.Path.Combine(FileSystem.CacheDirectory, "documents", Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(folder);
        string path = System.IO.Path.Combine(folder, fileName);
        await File.WriteAllBytesAsync(path, data);
        return path;
    }
}
