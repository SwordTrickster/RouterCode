// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Diagnostics;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

/// <summary>
/// Connect to OpenRouter: paste an API key (the usual way), or sign in with OpenRouter in the browser, which
/// creates a key for RouterCode (optionally with a spending limit and an expiry). Either way the result is a key.
/// </summary>
internal sealed class KeyDialog : Window
{
    private CancellationTokenSource? _signIn;

    public KeyDialog(string message)
    {
        Title = L.T("OpenRouter API key");
        Width = 560;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Look.Bg;
        Foreground = Look.TextBrush;
        FontFamily = Look.Ui;

        // ---- paste a key ----
        var box = new TextBox
        {
            PasswordChar = '•',
            Watermark = "sk-or-…",
            FontFamily = Look.Mono,
            FontSize = 13
        };
        var error = Look.Text("", 12.5, 1, FontWeight.Normal, Look.Error);
        error.IsVisible = false;
        error.TextWrapping = TextWrapping.Wrap;
        var save = DialogParts.Btn(L.T("Save"), true);
        var cancel = DialogParts.Btn(L.T("Cancel"));
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close(null);
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close(null);
            if (e.Key == Key.Return) Save();
        };

        void Save()
        {
            string key = (box.Text ?? "").Trim().TrimStart('﻿');
            if (!Config.IsPlausibleKey(key))
            {
                error.Text = L.T("That doesn't look like an API key: keys are letters, digits and symbols with no spaces.");
                error.IsVisible = true;
            }
            else
            {
                Close(key);
            }
        }

        // ---- or sign in with OpenRouter ----
        var limit = new NumericUpDown { Minimum = 0m, Maximum = 100000m, Increment = 5m, Value = 20m, FormatString = "0.##", FontFamily = Look.Mono, MinWidth = 130 };
        string[] expiryLabels = { L.T("never"), L.T("1 day"), L.T("7 days"), L.T("30 days"), L.T("90 days"), L.T("180 days"), L.T("1 year") };
        var expiry = new ComboBox { ItemsSource = expiryLabels, SelectedIndex = 0, MinWidth = 130, FontFamily = Look.Mono };
        var signIn = DialogParts.Btn(L.T("Sign in with OpenRouter…"));
        var status = Look.MutedText("", 12);
        status.TextWrapping = TextWrapping.Wrap;
        status.IsVisible = false;
        var link = new SelectableTextBlock { FontFamily = Look.Mono, FontSize = 11, Foreground = Look.Accent, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var stop = Look.SmallButton(L.T("Stop sign-in"), () => _signIn?.Cancel(), L.T("Stop waiting for the browser"));
        stop.IsVisible = false;
        stop.HorizontalAlignment = HorizontalAlignment.Left;

        signIn.Click += async (_, _) =>
        {
            if (_signIn != null) return;
            _signIn = new CancellationTokenSource();
            signIn.IsEnabled = false;
            error.IsVisible = false;
            status.Text = L.T("Your browser opens openrouter.ai — sign in there and confirm. RouterCode waits here (up to 10 minutes). Only continue if the address in the browser is openrouter.ai.");
            status.IsVisible = true;
            stop.IsVisible = true;
            try
            {
                string key = await OpenRouterSignIn.SignInAsync((double)(limit.Value ?? 0m), OpenRouterSignIn.Expirations[Math.Clamp(expiry.SelectedIndex, 0, OpenRouterSignIn.Expirations.Length - 1)], url =>
                {
                    link.Text = L.T("If no browser opened, open this address yourself:") + "\n" + url;
                    link.IsVisible = true;
                    if (Environment.GetEnvironmentVariable("ROUTERCODE_NO_BROWSER") != "1")
                    {
                        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                        catch (Exception) { }
                    }
                }, _signIn.Token);
                Close(key);
            }
            catch (OperationCanceledException ex)
            {
                // stopped here, cancelled in the browser, or no answer within 10 minutes
                error.Text = _signIn?.IsCancellationRequested == true ? L.T("Sign-in stopped.")
                    : ex.Message != new OperationCanceledException().Message ? ex.Message
                    : L.T("No answer from the browser within 10 minutes. Please try again.");
                error.IsVisible = true;
            }
            catch (Exception ex)
            {
                error.Text = L.F("Sign-in failed: {0}", ex.Message);
                error.IsVisible = true;
            }
            finally
            {
                _signIn?.Dispose();
                _signIn = null;
                signIn.IsEnabled = true;
                stop.IsVisible = false;
                status.IsVisible = false;
                link.IsVisible = false;
            }
        };
        Closing += (_, _) => _signIn?.Cancel();

        var options = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), RowDefinitions = new RowDefinitions("Auto,Auto"), Margin = new Thickness(0, 2, 0, 0) };
        void Put(Control c, int row, int col) { Grid.SetRow(c, row); Grid.SetColumn(c, col); c.Margin = new Thickness(0, 2, 12, 2); options.Children.Add(c); }
        Put(Look.MutedText(L.T("Spending limit for the new key (USD, 0 = none)"), 12), 0, 0);
        Put(limit, 0, 1);
        Put(Look.MutedText(L.T("Key expires after"), 12), 1, 0);
        Put(expiry, 1, 1);

        var description = Look.MutedText(L.T("Optional. Opens openrouter.ai in your browser; after you confirm, OpenRouter creates a key named \"RouterCode\" and hands it to this app. RouterCode never sees your password. You can delete the key on openrouter.ai at any time."), 12);
        description.TextWrapping = TextWrapping.Wrap;
        var signInPanel = new Border
        {
            Background = Look.Panel,
            BorderBrush = Look.Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    Look.Text(L.T("Or sign in with OpenRouter"), 13.5, 1, FontWeight.DemiBold),
                    description,
                    options,
                    signIn,
                    status,
                    link,
                    stop
                }
            }
        };

        var explain = Look.MutedText(L.T("Saved in routercode.json next to the app, encrypted for your Windows account. The OPENROUTER_API_KEY environment variable takes priority."));
        explain.TextWrapping = TextWrapping.Wrap;
        var intro = Look.Text(message);
        intro.TextWrapping = TextWrapping.Wrap;
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 10,
            Children =
            {
                Look.Text(L.T("Connect to OpenRouter"), 17, 1, FontWeight.DemiBold),
                intro,
                Look.Sel(L.T("Create a key at https://openrouter.ai/keys"), 12.5, false, Look.Accent),
                box,
                error,
                explain,
                signInPanel,
                DialogParts.Buttons(save, cancel)
            }
        };
        Opened += (_, _) => box.Focus();
    }
}
