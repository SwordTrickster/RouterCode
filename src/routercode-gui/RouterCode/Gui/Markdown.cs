// SPDX-License-Identifier: GPL-3.0-only
// RouterCode - Copyright (C) 2026 SwordTrickster

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace RouterCode.Gui;

internal static class Markdown
{
	private static readonly Regex Heading = new Regex("^(#{1,6})\\s+(.*?)\\s*#*\\s*$");

	private static readonly Regex ListItem = new Regex("^(\\s*)([-*+]|\\d{1,3}[.)])\\s+(.*)$");

	private static readonly Regex Rule = new Regex("^\\s*([-*_])(\\s*\\1){2,}\\s*$");

	private static readonly Regex Fence = new Regex("^\\s*(`{3,}|~{3,})\\s*([\\w+#.-]*)");

	private static readonly Regex TableSep = new Regex("^\\s*\\|?\\s*:?-{2,}:?\\s*(\\|\\s*:?-{2,}:?\\s*)*\\|?\\s*$");

	private static readonly Regex Inline = new Regex("(?<tick>`+)(?<code>.+?)\\k<tick>|\\*\\*(?<b>.+?)\\*\\*|__(?<b2>.+?)__|(?<![\\w*])\\*(?![\\s*])(?<i>[^*\\n]+?)(?<!\\s)\\*(?![\\w*])|(?<![\\w_])_(?![\\s_])(?<i2>[^_\\n]+?)(?<!\\s)_(?![\\w_])|\\[(?<lt>[^\\]\\n]+)\\]\\((?<lu>[^)\\s]+)\\)");

	public static Control Render(string P_0, Action<string> P_1)
	{
		string[] array = TextSafety.Clean(P_0).Split('\n');
		StackPanel panel = new StackPanel
		{
			Spacing = 8.0
		};
		List<string> para = new List<string>();
		int num = 0;
		while (num < array.Length)
		{
			string text = array[num];
			Match match = Fence.Match(text);
			if (match.Success)
			{
				FlushPara();
				string value = match.Groups[1].Value;
				string value2 = match.Groups[2].Value;
				List<string> list = new List<string>();
				num++;
				while (num < array.Length && !array[num].TrimStart().StartsWith(value))
				{
					list.Add(array[num++]);
				}
				num++;
				panel.Children.Add(CodeBlock(string.Join("\n", list), value2, P_1));
				continue;
			}
			if (string.IsNullOrWhiteSpace(text))
			{
				FlushPara();
				num++;
				continue;
			}
			Match match2 = Heading.Match(text);
			if (match2.Success)
			{
				FlushPara();
				double num2 = match2.Groups[1].Length switch
				{
					1 => 22.0, 
					2 => 19.0, 
					3 => 16.5, 
					_ => 15.0, 
				};
				SelectableTextBlock selectableTextBlock = InlineBlock(match2.Groups[2].Value, num2, true);
				selectableTextBlock.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
				panel.Children.Add(selectableTextBlock);
				num++;
			}
			else if (Rule.IsMatch(text))
			{
				FlushPara();
				panel.Children.Add(new Border
				{
					Height = 1.0,
					Background = Look.Line,
					Margin = new Thickness(0.0, 4.0)
				});
				num++;
			}
			else if (text.TrimStart().StartsWith('|') && num + 1 < array.Length && TableSep.IsMatch(array[num + 1]))
			{
				FlushPara();
				List<string> list2 = new List<string> { text };
				num += 2;
				while (num < array.Length && array[num].TrimStart().StartsWith('|'))
				{
					list2.Add(array[num++]);
				}
				panel.Children.Add(Table(list2));
			}
			else if (ListItem.IsMatch(text))
			{
				FlushPara();
				StackPanel stackPanel = new StackPanel
				{
					Spacing = 3.0
				};
				int num3 = 0;
				while (num < array.Length)
				{
					Match match3 = ListItem.Match(array[num]);
					if (match3.Success)
					{
						num3 = match3.Groups[1].Value.Replace("\t", "    ").Length / 2;
						stackPanel.Children.Add(ListRow(match3.Groups[2].Value, match3.Groups[3].Value, num3));
						num++;
						continue;
					}
					if (array[num].Length <= 0 || !char.IsWhiteSpace(array[num][0]) || string.IsNullOrWhiteSpace(array[num]))
					{
						break;
					}
					stackPanel.Children.Add(ListRow("", array[num].Trim(), num3));
					num++;
				}
				panel.Children.Add(stackPanel);
			}
			else if (text.TrimStart().StartsWith('>'))
			{
				FlushPara();
				List<string> list3 = new List<string>();
				while (num < array.Length && array[num].TrimStart().StartsWith('>'))
				{
					string text2 = array[num++].TrimStart();
					list3.Add(text2.Substring(1, text2.Length - 1).TrimStart());
				}
				panel.Children.Add(new Border
				{
					BorderBrush = Look.Line,
					BorderThickness = new Thickness(3.0, 0.0, 0.0, 0.0),
					Padding = new Thickness(10.0, 2.0, 0.0, 2.0),
					Child = InlineBlock(string.Join("\n", list3)),
					Opacity = 0.85
				});
			}
			else
			{
				para.Add(text);
				num++;
			}
		}
		FlushPara();
		return panel;
		void FlushPara()
		{
			if (para.Count != 0)
			{
				panel.Children.Add(InlineBlock(string.Join("\n", para)));
				para.Clear();
			}
		}
	}

	private static Control ListRow(string P_0, string P_1, int P_2)
	{
		string text = ((P_0.Length == 0) ? "" : (char.IsDigit(P_0[0]) ? P_0 : "•"));
		Grid obj = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*"),
			Margin = new Thickness(P_2 * 18, 0.0, 0.0, 0.0)
		};
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			MinWidth = 20.0,
			FontSize = 14.0,
			Opacity = 0.8
		};
		SelectableTextBlock selectableTextBlock = InlineBlock(P_1);
		Grid.SetColumn(selectableTextBlock, 1);
		obj.Children.Add(textBlock);
		obj.Children.Add(selectableTextBlock);
		return obj;
	}

	private static Control CodeBlock(string P_0, string P_1, Action<string> P_2)
	{
		Action<string> copy = P_2;
		string code = P_0;
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		Button button = Look.SmallButton(L.T("Copy"), delegate
		{
			copy(code);
		}, L.T("Copy this code"));
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(new TextBlock
		{
			Text = ((P_1.Length > 0) ? P_1 : L.T("code")),
			FontSize = 12.0,
			Opacity = 0.6,
			VerticalAlignment = VerticalAlignment.Center
		});
		ScrollViewer scrollViewer = new ScrollViewer
		{
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = Look.Sel(code, 13.0, true, null, false)
		};
		return new Border
		{
			Background = Look.Faint,
			CornerRadius = new CornerRadius(6.0),
			Padding = new Thickness(10.0, 6.0, 10.0, 10.0),
			Child = new StackPanel
			{
				Children = 
				{
					(Control)dockPanel,
					(Control)scrollViewer
				}
			}
		};
	}

	private static Control Table(List<string> P_0)
	{
		List<List<string>> list = P_0.Select(Cells).ToList();
		int num = list.Max((List<string> r) => r.Count);
		Grid grid = new Grid();
		for (int i = 0; i < num; i++)
		{
			grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
		}
		for (int j = 0; j < list.Count; j++)
		{
			grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
			for (int k = 0; k < num; k++)
			{
				string text = ((k < list[j].Count) ? list[j][k] : "");
				Border border = new Border
				{
					BorderBrush = Look.Line,
					BorderThickness = new Thickness(0.0, 0.0, 0.0, 1.0),
					Padding = new Thickness(8.0, 5.0),
					Background = ((j == 0) ? Look.Faint : null),
					Child = InlineBlock(text, 13.5, j == 0)
				};
				Grid.SetRow(border, j);
				Grid.SetColumn(border, k);
				grid.Children.Add(border);
			}
		}
		return new ScrollViewer
		{
			HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
			VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = grid
		};
		static List<string> Cells(string row)
		{
			string text2 = row.Trim();
			if (text2.StartsWith('|'))
			{
				string text3 = text2;
				text2 = text3.Substring(1, text3.Length - 1);
			}
			if (text2.EndsWith('|'))
			{
				string text3 = text2;
				text2 = text3.Substring(0, text3.Length - 1);
			}
			return (from c in text2.Split('|')
				select c.Trim()).ToList();
		}
	}

	public static SelectableTextBlock InlineBlock(string P_0, double P_1 = 14.0, bool P_2 = false)
	{
		SelectableTextBlock obj = new SelectableTextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			FontSize = P_1,
			Inlines = new InlineCollection()
		};
		AddInlines(obj.Inlines, P_0, P_2, false);
		return obj;
	}

	private static void AddText(InlineCollection P_0, string P_1, bool P_2, bool P_3, IBrush? P_4 = null, bool P_5 = false)
	{
		string[] array = P_1.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			if (i > 0)
			{
				P_0.Add(new LineBreak());
			}
			if (array[i].Length != 0)
			{
				Run run = new Run(array[i])
				{
					FontWeight = (P_2 ? FontWeight.DemiBold : FontWeight.Normal),
					FontStyle = (P_3 ? FontStyle.Italic : FontStyle.Normal)
				};
				if (P_4 != null)
				{
					run.Foreground = P_4;
				}
				if (P_5)
				{
					run.TextDecorations = TextDecorations.Underline;
				}
				P_0.Add(run);
			}
		}
	}

	private static void AddInlines(InlineCollection P_0, string P_1, bool P_2, bool P_3)
	{
		int num = 0;
		foreach (Match item in Inline.Matches(P_1))
		{
			if (item.Index > num)
			{
				int num2 = num;
				AddText(P_0, P_1.Substring(num2, item.Index - num2), P_2, P_3);
			}
			if (item.Groups["code"].Success)
			{
				P_0.Add(new Run(item.Groups["code"].Value.Trim())
				{
					FontFamily = Look.Mono,
					Background = Look.Faint,
					FontSize = 13.0
				});
			}
			else if (item.Groups["b"].Success)
			{
				AddInlines(P_0, item.Groups["b"].Value, true, P_3);
			}
			else if (item.Groups["b2"].Success)
			{
				AddInlines(P_0, item.Groups["b2"].Value, true, P_3);
			}
			else if (item.Groups["i"].Success)
			{
				AddInlines(P_0, item.Groups["i"].Value, P_2, true);
			}
			else if (item.Groups["i2"].Success)
			{
				AddInlines(P_0, item.Groups["i2"].Value, P_2, true);
			}
			else
			{
				string value = item.Groups["lt"].Value;
				string value2 = item.Groups["lu"].Value;
				AddText(P_0, value, P_2, P_3, Look.Accent, true);
				if (value2 != value)
				{
					AddText(P_0, " (" + value2 + ")", false, false, Look.Muted);
				}
			}
			num = item.Index + item.Length;
		}
		if (num < P_1.Length)
		{
			int num2 = num;
			AddText(P_0, P_1.Substring(num2, P_1.Length - num2), P_2, P_3);
		}
	}
}
