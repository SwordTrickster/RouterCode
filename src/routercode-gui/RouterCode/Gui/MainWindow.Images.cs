// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace RouterCode.Gui;

/// <summary>Image generation: /image, the image model picker, and images shown in the chat.</summary>
internal sealed partial class MainWindow
{
    /// <summary>/image [aspect] prompt — e.g. "/image 16:9 a lighthouse at dusk".</summary>
    private async Task GenerateImageCommand(string arg)
    {
        if (_agent == null)
        {
            Notice(L.T("Open a project folder first."));
            return;
        }
        string prompt = arg.Trim();
        string? aspect = null;
        var m = Regex.Match(prompt, @"^(\d{1,2}:\d{1,2}|auto)\s+(.+)$", RegexOptions.Singleline);
        if (m.Success)
        {
            aspect = m.Groups[1].Value;
            prompt = m.Groups[2].Value.Trim();
        }
        if (prompt.Length == 0)
        {
            Notice(L.T("Usage: /image a red fox in the snow — optionally with an aspect ratio first: /image 16:9 …"), NoticeKind.Warning);
            return;
        }
        ChatTab tab = _active;
        Agent agent = _agent;
        tab.StickToBottom = true;
        var entry = new System.Text.Json.Nodes.JsonObject { ["kind"] = "user", ["text"] = "/image " + arg.Trim() };
        RecordExtra(tab, entry, null);
        AddUser(tab, "/image " + arg.Trim(), post: new PostRef(tab, "/image " + arg.Trim(), Entry: entry));
        Notice(tab, L.F("Generating an image with {0}…", _config.ImageModel), NoticeKind.Info);
        try
        {
            GeneratedImage image = await agent.GenerateImage(prompt, aspect, CancellationToken.None);
            ShowImage(tab, image.Bytes,
                L.F("{0} · {1}", image.Model, image.Cost > 0 ? SpendGuard.Money(image.Cost) : L.T("cost not reported")),
                SuggestedName(prompt) + image.Extension, forId: entry["id"]?.ToString());
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException or FormatException or TaskCanceledException)
        {
            Notice(tab, L.F("Image generation failed: {0}", ex.Message), NoticeKind.Error);
        }
        SaveTab(tab);
        UpdateStatus();
    }

    private Task ChooseImageModel() => ChooseModel(images: true);

    /// <summary>Shows an image in a tab's chat, with a Save as… button.</summary>
    private void ShowImage(ChatTab tab, byte[] image, string caption, string suggestedName, bool record = true, string? forId = null)
    {
        Control picture;
        try
        {
            using var stream = new MemoryStream(image);
            picture = new Image
            {
                Source = new Bitmap(stream),
                MaxWidth = 520,
                MaxHeight = 520,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            Previewable(picture, image, suggestedName, () => SaveImage(image, suggestedName));
        }
        catch (Exception)
        {
            Notice(tab, L.T("The image could not be displayed."), NoticeKind.Warning);
            return;
        }
        var save = Look.SmallButton(L.T("Save as…"), async () => await SaveImage(image, suggestedName), L.T("Save this image to a file"));
        var edit = Look.SmallButton(L.T("Edit this image"), () => EditThisImage(tab, image), L.T("Your next message in image mode changes this image"));
        edit.Margin = new Thickness(0, 0, 6, 0);
        var footer = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(save, Dock.Right);
        DockPanel.SetDock(edit, Dock.Right);
        footer.Children.Add(save);
        footer.Children.Add(edit);
        footer.Children.Add(new TextBlock
        {
            Text = TextSafety.Clean(caption),
            FontFamily = Look.Mono,
            FontSize = 11.5,
            Foreground = Look.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        AddToChat(tab, new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new StackPanel { Children = { picture, footer } }
        });
        if (record)
            RecordExtra(tab, new System.Text.Json.Nodes.JsonObject { ["kind"] = "image", ["caption"] = caption, ["name"] = suggestedName, ["for"] = forId }, image);
    }

    /// <summary>Save dialog (starts in the project folder); you choose where the file goes.</summary>
    private async Task SaveImage(byte[] image, string suggestedName)
    {
        IStorageFolder? start = _agent?.Cwd is { } cwd ? await StorageProvider.TryGetFolderFromPathAsync(cwd) : null;
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = L.T("Save image"),
            SuggestedFileName = suggestedName,
            SuggestedStartLocation = start,
            DefaultExtension = Path.GetExtension(suggestedName).TrimStart('.')
        });
        if (file == null) return;
        try
        {
            if (file.TryGetLocalPath() is { } local)
            {
                await File.WriteAllBytesAsync(local, image);
            }
            else
            {
                await using Stream output = await file.OpenWriteAsync();
                await output.WriteAsync(image);
            }
            Notice(L.F("Image saved: {0}", file.TryGetLocalPath() ?? file.Name), NoticeKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice(L.F("Could not save the image: {0}", ex.Message), NoticeKind.Error);
        }
    }

    /// <summary>A file name from the first words of the prompt, e.g. "a-red-fox-in".</summary>
    private static string SuggestedName(string prompt)
    {
        var words = Regex.Matches(prompt.ToLowerInvariant(), @"[\p{L}\p{Nd}]+").Select(w => w.Value).Take(5).ToList();
        string name = string.Join("-", words);
        if (name.Length > 40) name = name[..40].TrimEnd('-');
        return name.Length == 0 ? "image" : name;
    }

    // ---------- pictures and image prompts saved with the chat ----------

    /// <summary>Remembers an image prompt or picture for this chat; pictures go to their own encrypted file.</summary>
    private void RecordExtra(ChatTab tab, System.Text.Json.Nodes.JsonObject entry, byte[]? image)
    {
        entry["after"] = tab.Agent?.Messages.Count ?? 0;
        entry["id"] ??= Guid.NewGuid().ToString("N");
        if (image != null && tab.Agent != null)
        {
            int n = tab.NextImageIndex++;
            entry["img"] = n;
            SessionStore.SaveImage(tab.Agent.Cwd, tab.Id, n, image);
        }
        tab.Extras.Add((entry, image));
    }

    private static int ExtraPosition(System.Text.Json.Nodes.JsonObject entry)
        => entry["after"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<int>(out int after) ? after : 0;

    /// <summary>Shows a saved prompt or picture again when a chat is reopened (without recording it twice).</summary>
    private void RenderExtra(ChatTab tab, System.Text.Json.Nodes.JsonObject entry, byte[]? image)
    {
        if (IsAttachment(entry)) return; // shown inside the message it belongs to
        if (entry["kind"]?.ToString() == "user")
        {
            string text = entry["text"]?.ToString() ?? "";
            AddUser(tab, text, post: new PostRef(tab, text, Entry: entry), pictures: ReferencesOf(tab, entry).Attachments);
        }
        else if (image != null)
        {
            ShowImage(tab, image, entry["caption"]?.ToString() ?? "", entry["name"]?.ToString() ?? "image.png", record: false);
        }
        else
        {
            Notice(tab, L.T("(A picture of this chat isn't available on this PC.)"), NoticeKind.Info);
        }
    }

    // ---------- image mode: messages go straight to the image model ----------

    private Border _editChip = null!;
    private Image _editChipThumb = null!;
    private TextBlock _editChipText = null!;
    private byte[]? _chipShowing;
    private System.Collections.Generic.List<ImageModel>? _imageModels;

    /// <summary>The strip above the input: "your next message edits this image ✕".</summary>
    private Border BuildEditChip()
    {
        _editChipThumb = new Image { Width = 36, Height = 36, Stretch = Stretch.UniformToFill, Margin = new Thickness(0, 0, 10, 0) };
        _editChipText = new TextBlock { FontSize = 12, Foreground = Look.Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var clear = Look.SmallButton("✕", () =>
        {
            _active.EditImage = null;
            UpdateStatus();
            _input.Focus();
        }, L.T("Start a new image instead"));
        Avalonia.Automation.AutomationProperties.SetName(clear, L.T("Start a new image instead"));
        var dock = new DockPanel();
        DockPanel.SetDock(_editChipThumb, Dock.Left);
        DockPanel.SetDock(clear, Dock.Right);
        dock.Children.Add(_editChipThumb);
        dock.Children.Add(clear);
        dock.Children.Add(_editChipText);
        _editChip = new Border
        {
            Background = Look.Faint,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6),
            Margin = new Thickness(27, 0, 0, 8),
            Child = dock,
            IsVisible = false
        };
        return _editChip;
    }

    private async Task EnsureImageModels()
    {
        if (_imageModels != null || _agent == null) return;
        try
        {
            _imageModels = await _agent.FetchImageModels();
            UpdateStatus();
        }
        catch
        {
            // without the list we just assume the model can edit; OpenRouter will say if it can't
        }
    }

    /// <summary>0 = the image model can't take an input image; null = unknown.</summary>
    private int? MaxReferences(string model) => _imageModels?.FirstOrDefault(m => m.Id == model)?.MaxReferences;

    /// <summary>Composer and status details for the active tab's mode.</summary>
    private void SyncImageComposer()
    {
        if (_editChip == null || _active == null) return;
        try { SyncImageComposerCore(); } finally { SyncEditingStrip(); }
    }

    private void SyncImageComposerCore()
    {
        bool image = _active.ImageMode;
        _effortBtn.IsVisible = !image && _effortBtn.IsVisible;
        _modeBtn.IsVisible = !image;
        _input.Watermark = image
            ? L.F("Describe an image for {0}…  (sent directly, no agent)", _config.ImageModel)
            : L.T("Message RouterCode…  (drop files here to @mention them)");
        if (image)
        {
            _modeStatus.Text = "🖼 " + L.T("Image mode");
            _modeStatus.Foreground = Look.Accent;
        }

        bool canEdit = MaxReferences(_config.ImageModel) != 0;
        byte[]? edit = image && canEdit ? _active.EditImage : null;
        _editChip.IsVisible = edit != null;
        if (edit != null && !ReferenceEquals(edit, _chipShowing))
        {
            try
            {
                using var stream = new MemoryStream(edit);
                _editChipThumb.Source = new Bitmap(stream);
            }
            catch
            {
                _editChipThumb.Source = null;
            }
            _chipShowing = edit;
        }
        _editChipText.Text = L.T("Your next message edits this image. ✕ starts a new one.");

        bool canAttach = CanAttach(_active);
        _attachBtn.IsVisible = canAttach;
        _transparentBox.IsVisible = image && SupportsTransparent(_config.ImageModel);
        _syncingTransparent = true;
        _transparentBox.IsChecked = _active.Transparent;
        _syncingTransparent = false;
        var attachments = canAttach ? _active.Attachments : new System.Collections.Generic.List<byte[]>();
        _attachStripHost.IsVisible = attachments.Count > 0;
        if (attachments.Count != _stripShowing.Count || !attachments.Zip(_stripShowing).All(p => ReferenceEquals(p.First, p.Second)))
        {
            _attachStrip.Children.Clear();
            foreach (byte[] picture in attachments) _attachStrip.Children.Add(AttachmentThumb(_active, picture));
            _stripShowing = attachments.ToList();
        }
        _attachText.Text = image
            ? L.F("Attached: {0} — sent with your next message as reference pictures.", attachments.Count)
            : L.F("Attached: {0} — the model sees them with your next message.", attachments.Count);
    }

    // ---------- attachments: your own pictures as references ----------

    private const long MaxAttachmentBytes = 20L * 1024 * 1024;
    private static readonly string[] PictureExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".gif" };
    private Button _attachBtn = null!;
    private CheckBox _transparentBox = null!;
    private bool _syncingTransparent;
    private Border _attachStripHost = null!;
    private WrapPanel _attachStrip = null!;
    private TextBlock _attachText = null!;
    private System.Collections.Generic.List<byte[]> _stripShowing = new();

    /// <summary>Click opens the picture at full resolution (ImagePreview).</summary>
    private Control Previewable(Control control, byte[] data, string name, Func<Task>? save)
    {
        control.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        ToolTip.SetTip(control, L.T("Click to view at full size"));
        control.Tapped += (_, e) =>
        {
            ImagePreview.Show(this, data, name, save);
            e.Handled = true;
        };
        return control;
    }

    private static bool IsPictureFile(string path) => PictureExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    private bool SupportsTransparent(string model) => _imageModels?.FirstOrDefault(m => m.Id == model)?.Transparent ?? false;

    private static Bitmap? TryBitmap(byte[] data)
    {
        try
        {
            using var stream = new MemoryStream(data);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }

    private Button BuildAttachButton()
    {
        var button = Look.TopButton("📎 " + L.T("Attach"));
        button.FontSize = 11.5;
        button.Padding = new Thickness(8, 2);
        button.Click += async (_, _) => await PickAttachments();
        ToolTip.SetTip(button, L.T("Attach pictures (or drop image files here, or paste a screenshot with Ctrl+V)"));
        Avalonia.Automation.AutomationProperties.SetName(button, L.T("Attach pictures"));
        button.IsVisible = false;
        return button;
    }

    private CheckBox BuildTransparentBox()
    {
        var box = new CheckBox
        {
            Content = L.T("Transparent background"),
            FontSize = 11.5,
            Foreground = Look.Muted,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 8, 0),
            MinHeight = 0,
            IsVisible = false
        };
        box.IsCheckedChanged += (_, _) =>
        {
            if (!_syncingTransparent && _active != null) _active.Transparent = box.IsChecked == true;
        };
        ToolTip.SetTip(box, L.T("Ask the model for a PNG with an alpha-transparent background (this tab)"));
        return box;
    }

    private Border BuildAttachStrip()
    {
        _attachStrip = new WrapPanel();
        _attachText = new TextBlock { FontSize = 12, Foreground = Look.Muted, TextWrapping = TextWrapping.Wrap };
        _attachStripHost = new Border
        {
            Background = Look.Faint,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 6, 6, 4),
            Margin = new Thickness(27, 0, 0, 8),
            Child = new StackPanel { Children = { _attachStrip, _attachText } },
            IsVisible = false
        };
        return _attachStripHost;
    }

    private Control AttachmentThumb(ChatTab tab, byte[] picture)
    {
        var remove = Look.SmallButton("✕", () =>
        {
            tab.Attachments.Remove(picture);
            UpdateStatus();
            _input.Focus();
        }, L.T("Remove this picture"));
        remove.Padding = new Thickness(5, 0);
        remove.FontSize = 10;
        remove.MinHeight = 0;
        remove.Focusable = false;
        remove.HorizontalAlignment = HorizontalAlignment.Right;
        remove.VerticalAlignment = VerticalAlignment.Top;
        Avalonia.Automation.AutomationProperties.SetName(remove, L.T("Remove this picture"));
        return new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(4),
            ClipToBounds = true,
            Margin = new Thickness(0, 0, 6, 6),
            Child = new Grid
            {
                Children =
                {
                    Previewable(new Image { Source = TryBitmap(picture), Stretch = Stretch.UniformToFill }, picture, L.T("attachment"), null),
                    remove
                }
            }
        };
    }

    private async Task PickAttachments()
    {
        ChatTab tab = _active;
        if (!CanAttach(tab)) return;
        IStorageFolder? start = _agent?.Cwd is { } cwd ? await StorageProvider.TryGetFolderFromPathAsync(cwd) : null;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = L.T("Attach pictures"),
            AllowMultiple = true,
            SuggestedStartLocation = start,
            FileTypeFilter = new[] { new FilePickerFileType(L.T("Images")) { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.gif" } } }
        });
        var paths = files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Select(p => p!).ToList();
        if (paths.Count > 0) AttachFiles(tab, paths);
        _input.Focus();
    }

    /// <summary>Pictures can be attached: image mode with a model that takes references, or a chat model that sees images.</summary>
    private bool CanAttach(ChatTab tab)
        => tab.ImageMode ? MaxReferences(_config.ImageModel) != 0 : ModelCache.Find(_config.Model)?.Images != false;

    /// <summary>How many pictures may be attached: the image model's limit, or 10 for a chat model.</summary>
    private int AttachLimit(ChatTab tab)
        => tab.ImageMode ? (MaxReferences(_config.ImageModel) ?? 16) - (tab.EditImage != null ? 1 : 0) : 10;

    /// <summary>Reads pictures you chose into the tab's attachments (only real PNG/JPEG/WebP/GIF data, at most 20 MB each).</summary>
    private void AttachFiles(ChatTab tab, System.Collections.Generic.IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            string name = Path.GetFileName(path);
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) continue;
                if (info.Length > MaxAttachmentBytes)
                {
                    Notice(tab, L.F("{0} is larger than 20 MB and was not attached.", name), NoticeKind.Warning);
                    continue;
                }
                if (!AttachData(tab, File.ReadAllBytes(path), name)) break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Notice(tab, L.F("Could not read {0}: {1}", name, ex.Message), NoticeKind.Error);
            }
        }
        UpdateStatus();
    }

    /// <summary>Adds one picture; false when no more can be attached.</summary>
    private bool AttachData(ChatTab tab, byte[] data, string name)
    {
        if (!CanAttach(tab))
        {
            Notice(tab, tab.ImageMode
                ? L.F("{0} can't use reference pictures. Choose another image model (/image-model) to attach pictures.", _config.ImageModel)
                : L.F("{0} can't see pictures. Choose a model with image input (Input: Image in the model list).", _config.Model), NoticeKind.Warning);
            return false;
        }
        if (tab.Attachments.Count >= AttachLimit(tab))
        {
            Notice(tab, L.F("Up to {0} pictures can be attached here; {1} was not attached.", Math.Max(0, AttachLimit(tab)), name), NoticeKind.Warning);
            return false;
        }
        if (Agent.ImageFormat(data) == null)
        {
            Notice(tab, L.F("{0} is not a PNG, JPEG, WebP or GIF picture and was not attached.", name), NoticeKind.Warning);
            return true;
        }
        if (data.Length > MaxAttachmentBytes)
        {
            Notice(tab, L.F("{0} is larger than 20 MB and was not attached.", name), NoticeKind.Warning);
            return true;
        }
        if (!tab.Attachments.Any(x => x.AsSpan().SequenceEqual(data))) tab.Attachments.Add(data);
        return true;
    }

    /// <summary>Ctrl+V: when the clipboard holds a picture (and no text), it is attached; copied picture files too.</summary>
    private async Task PastePictures()
    {
        if (Clipboard is not { } clipboard) return;
        ChatTab tab = _active;
        try
        {
            if (!string.IsNullOrEmpty(await clipboard.TryGetTextAsync())) return;
            if (await clipboard.TryGetBitmapAsync() is { } bitmap)
            {
                using var stream = new MemoryStream();
                bitmap.Save(stream);
                AttachData(tab, stream.ToArray(), L.T("pasted picture"));
                UpdateStatus();
                return;
            }
            if (await clipboard.TryGetFilesAsync() is { } files)
            {
                var pictures = files.Select(f => f.TryGetLocalPath()).Where(p => p != null && IsPictureFile(p)).Select(p => p!).ToList();
                if (pictures.Count > 0) AttachFiles(tab, pictures);
            }
        }
        catch (Exception ex)
        {
            Notice(tab, L.F("Could not paste the picture: {0}", ex.Message), NoticeKind.Warning);
        }
    }

    /// <summary>Image mode: the message is the prompt; the last image is edited if the model supports it.</summary>
    private async Task SendImageMessage(ChatTab tab, Agent agent, string text,
        System.Collections.Generic.List<byte[]>? attachments = null, bool? transparent = null)
    {
        string prompt = text;
        string? aspect = null;
        var m = Regex.Match(prompt, @"^(\d{1,2}:\d{1,2}|auto)\s+(.+)$", RegexOptions.Singleline);
        if (m.Success)
        {
            aspect = m.Groups[1].Value;
            prompt = m.Groups[2].Value.Trim();
        }
        string model = _config.ImageModel;
        int? max = MaxReferences(model);
        attachments ??= tab.Attachments.ToList();
        tab.Attachments.Clear();
        byte[]? reference = max == 0 ? null : tab.EditImage;
        if (max == 0 && attachments.Count > 0)
        {
            Notice(tab, L.F("{0} can't use reference pictures, so the attached pictures were not sent.", model), NoticeKind.Warning);
            attachments.Clear();
        }
        int room = (max ?? 16) - (reference != null ? 1 : 0);
        if (attachments.Count > room)
        {
            Notice(tab, L.F("{0} takes up to {1} reference pictures; only the first {1} were sent.", model, max ?? 16), NoticeKind.Warning);
            attachments = attachments.Take(Math.Max(0, room)).ToList();
        }
        var references = new System.Collections.Generic.List<byte[]>();
        if (reference != null) references.Add(reference);
        references.AddRange(attachments);
        bool clear = transparent ?? (tab.Transparent && SupportsTransparent(model));

        var entry = new System.Text.Json.Nodes.JsonObject { ["kind"] = "user", ["text"] = text };
        if (clear) entry["transparent"] = true;
        RecordExtra(tab, entry, null);
        var refs = new System.Text.Json.Nodes.JsonArray();
        if (reference != null && tab.Extras.FirstOrDefault(e => ReferenceEquals(e.Image, reference)).Entry?["id"] is System.Text.Json.Nodes.JsonNode editId)
            refs.Add(editId.DeepClone());
        foreach (byte[] picture in attachments)
        {
            var attached = new System.Text.Json.Nodes.JsonObject { ["kind"] = "attachment", ["for"] = entry["id"]?.ToString() };
            RecordExtra(tab, attached, picture);
            refs.Add(attached["id"]!.DeepClone());
        }
        if (refs.Count > 0) entry["refs"] = refs;
        AddUser(tab, text, post: new PostRef(tab, text, Entry: entry), pictures: attachments);
        MaybeSetTitle(tab, text);
        tab.StickToBottom = true;
        SetBusy(tab, true);
        using var cts = new CancellationTokenSource();
        tab.ImageCts = cts;
        Notice(tab, reference != null ? L.F("Editing the image with {0}…", model)
            : attachments.Count > 0 ? L.F("Generating an image from {0} attached pictures with {1}…", attachments.Count, model)
            : L.F("Generating an image with {0}…", model), NoticeKind.Info);
        try
        {
            GeneratedImage image = await agent.GenerateImage(prompt, aspect, cts.Token, references, model, clear);
            tab.EditImage = image.Bytes;
            ShowImage(tab, image.Bytes,
                L.F("{0} · {1}", image.Model, image.Cost > 0 ? SpendGuard.Money(image.Cost) : L.T("cost not reported")),
                SuggestedName(prompt) + image.Extension, forId: entry["id"]?.ToString());
            if (MaxReferences(model) == 0)
                Notice(tab, L.F("{0} can't edit images, so each message makes a new one.", model), NoticeKind.Info);
        }
        catch (OperationCanceledException)
        {
            Notice(tab, L.T("Stopped."), NoticeKind.Warning);
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException or FormatException)
        {
            Notice(tab, L.F("Image generation failed: {0}", ex.Message), NoticeKind.Error);
        }
        finally
        {
            tab.ImageCts = null;
            SetBusy(tab, false);
            Attention();
            _ = RefreshKeyInfo();
            SaveTab(tab);
            UpdateStatus();
        }
    }

    /// <summary>"Edit this image" on an image card: the next image-mode message edits it.</summary>
    private void EditThisImage(ChatTab tab, byte[] image)
    {
        tab.EditImage = image;
        if (!ChatTab.ImageMain) SetImageMain(true);
        if (tab != _active) ActivateTab(tab);
        UpdateStatus();
        _input.Focus();
    }

    /// <summary>Fills in the price line of an image approval card once OpenRouter answers.</summary>
    private static async Task FillImagePrice(Agent agent, string model, string aspect, TextBlock line)
    {
        string? price = await agent.ImagePrice(model);
        line.Text = L.F("Model: {0}{1} · price: {2}", model, aspect, price ?? L.T("unknown — the actual cost is shown afterwards"));
    }
}
