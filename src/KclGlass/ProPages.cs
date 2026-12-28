using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using PCL;
using McInstance = PCL.ModMinecraft.McInstance;
using McInstanceState = PCL.ModMinecraft.McInstanceState;
using PreviewClickEventHandler = PCL.MyRadioButton.PreviewClickEventHandler;
using RouteEventArgs = PCL.ModBase.RouteEventArgs;
using HintType = PCL.ModMain.HintType;
using Application = System.Windows.Application;

namespace KclGlass;

internal static class ProPages
{
	private static readonly string[] RamTypes = new string[3] { "跟随全局", "自动分配", "自定义" };

	private static int _onboardStep = 0;

	private static FrameworkElement HostSearch;

	private static bool _instanceListView;

	private static ScrollViewer Page(StackPanel stack)
	{
		stack.Margin = new Thickness(0.0, 0.0, 0.0, 18.0);
		return KclUi.Scroll(stack, 10.0);
	}

	public static UIElement BuildOverview()
	{
		StackPanel stackPanel = KclUi.PageStack();
		stackPanel.Children.Add(KclUi.Header(KclL.T("KCL PRO 工作台", "KCL PRO Workbench"), KclL.T("实时液态玻璃 · 全部扩展功能一处直达", "Liquid glass · every KCL tool in one place")));
		McInstance sel = KclUtil.Selected;
		StackPanel stackPanel2 = new StackPanel();
		if (sel != (McInstance)null)
		{
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			StackPanel stackPanel3 = new StackPanel();
			stackPanel3.Children.Add(KclUi.Label(KclL.T("当前版本", "Selected instance"), 10.8, bold: false, sub: true));
			stackPanel3.Children.Add(KclUi.Label(sel.Name ?? "?", 19.0, bold: true));
			stackPanel3.Children.Add(KclUi.Label(sel.Info + "  ·  " + sel.PathVersion, 10.5, bold: false, sub: true));
			grid.Children.Add(stackPanel3);
			Border border = KclUi.Button(KclL.T("启动游戏", "Launch"), delegate
			{
				KclHub.Close();
				KclUtil.LaunchInstance(sel, autoJoinServer: false);
			}, primary: true, 13.0);
			border.VerticalAlignment = VerticalAlignment.Center;
			Grid.SetColumn(border, 1);
			grid.Children.Add(border);
			stackPanel2.Children.Add(grid);
			KclUi.AddGap(stackPanel2, 10.0);
			WrapPanel wrapPanel = new WrapPanel();
			wrapPanel.Children.Add(KclUi.Button(KclL.T("启动与内存设置", "Launch & RAM"), delegate
			{
				KclHub.Open("launch");
			}, primary: false, 11.5, small: true));
			wrapPanel.Children.Add(new Border
			{
				Width = 8.0
			});
			wrapPanel.Children.Add(KclUi.Button(KclL.T("查看存档地图", "World Map"), delegate
			{
				KclHub.OpenWorldMap();
			}, primary: false, 11.5, small: true));
			wrapPanel.Children.Add(new Border
			{
				Width = 8.0
			});
			wrapPanel.Children.Add(KclUi.Button(KclL.T("切换版本", "Switch Version"), delegate
			{
				KclHub.Open("instances");
			}, primary: false, 11.5, small: true));
			wrapPanel.Children.Add(new Border
			{
				Width = 8.0
			});
			wrapPanel.Children.Add(KclUi.Button(KclL.T("Java 管理", "Java"), delegate
			{
				KclHub.Open("java");
			}, primary: false, 11.5, small: true));
			stackPanel2.Children.Add(wrapPanel);
		}
		else
		{
			stackPanel2.Children.Add(KclUi.Label(KclL.T("还没有选中版本。请先到「版本管理」选择或安装一个游戏版本。", "No instance selected. Pick or install one in Instances."), 12.5, bold: false, sub: true));
			KclUi.AddGap(stackPanel2, 10.0);
			stackPanel2.Children.Add(KclUi.Button(KclL.T("打开版本管理", "Open Instances"), delegate
			{
				KclHub.Open("instances");
			}, primary: true, 12.0));
		}
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel2, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		stackPanel.Children.Add(OverviewTiles());
		KclUi.AddGap(stackPanel, 12.0);
		StackPanel stackPanel4 = new StackPanel();
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid2.Children.Add(KclUi.Label(KclL.T("最近存档 · 一键继续", "Recent Worlds"), 15.0, bold: true));
		Border element = KclUi.LinkButton(KclL.T("全部存档 →", "All worlds →"), delegate
		{
			KclHub.Open("saves");
		});
		Grid.SetColumn(element, 1);
		grid2.Children.Add(element);
		stackPanel4.Children.Add(grid2);
		KclUi.AddGap(stackPanel4, 6.0);
		List<WorldInfo> list = WorldData.RecentWorlds(4);
		if (list.Count == 0)
		{
			stackPanel4.Children.Add(KclUi.Label(KclL.T("未找到存档。", "No worlds found."), 11.8, bold: false, sub: true));
		}
		else
		{
			foreach (WorldInfo w in list)
			{
				Grid grid3 = new Grid
				{
					Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
				};
				grid3.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				});
				grid3.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				StackPanel stackPanel5 = new StackPanel();
				stackPanel5.Children.Add(KclUi.Label(w.Name ?? "?", 13.0, bold: true));
				stackPanel5.Children.Add(KclUi.Label(((w.Instance != (McInstance)null) ? (w.Instance.Name + "  ·  ") : "") + w.LastWrite.ToString("yyyy-MM-dd HH:mm"), 10.3, bold: false, sub: true));
				grid3.Children.Add(stackPanel5);
				StackPanel stackPanel6 = new StackPanel
				{
					Orientation = Orientation.Horizontal
				};
				Border element2 = KclUi.Button(KclL.T("继续游玩", "Continue"), delegate
				{
					KclHub.Close();
					KclUtil.QuickPlaySave(w.Instance, w.FolderName);
				}, primary: true, 11.0, small: true);
				Border border2 = KclUi.Button(KclL.T("地图", "Map"), delegate
				{
					KclHub.OpenWorldMap(w.Path);
				}, primary: false, 11.0, small: true);
				border2.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
				stackPanel6.Children.Add(element2);
				stackPanel6.Children.Add(border2);
				Grid.SetColumn(stackPanel6, 1);
				stackPanel6.VerticalAlignment = VerticalAlignment.Center;
				grid3.Children.Add(stackPanel6);
				stackPanel4.Children.Add(grid3);
			}
		}
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel4, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 2
		};
		AddTile(uniformGrid, KclL.T("AI 工坊", "AI Studio"), KclL.T("多模型 / 工具调用 / 技能包", "Models · tools · skills"), "ai", KclUi.Good);
		AddTile(uniformGrid, KclL.T("账号中心", "Accounts"), KclL.T("多账号切换 · 正版/离线/外置", "MS / offline / Yggdrasil"), "accounts", KclUi.Accent);
		AddTile(uniformGrid, KclL.T("皮肤与披风", "Skins & Capes"), KclL.T("本地皮肤库 · 离线实装 · 披风", "Library · offline apply · capes"), "skins", KclUi.Accent2);
		AddTile(uniformGrid, KclL.T("存档地图与种子", "World & Seeds"), KclL.T("2D/3D 地图 · 种子探索", "2D/3D map · seed search"), "world", KclUi.Warn);
		AddTile(uniformGrid, KclL.T("投影 3D 预览", "Schematic 3D"), KclL.T("投影管理与方块统计", "Schematics & block stats"), "schematic", KclUi.Warn);
		AddTile(uniformGrid, KclL.T("Java 管理与下载", "Java Manager"), KclL.T("扫描/排序/多发行版安装", "Scan / order / download"), "java", KclUi.Accent);
		AddTile(uniformGrid, KclL.T("启动诊断", "Diagnostics"), KclL.T("Mod 体检 · 更新检查 · 实例备份 · 崩溃分析 · 镜像测速", "Mod health · updates · backup · crash · mirrors"), "diagnostics", KclUi.Warn);
		AddTile(uniformGrid, KclL.T("收藏服务器", "Favorite Servers"), KclL.T("测延迟/在线人数 · 一键进服", "Ping · players · quick join"), "servers", KclUi.Accent);
		AddTile(uniformGrid, KclL.T("资源与光影", "Packs & Shaders"), KclL.T("资源包/光影切换 · 整合包导入导出", "Resource/shader switch · modpack import/export"), "packs", KclUi.Accent2);
		AddTile(uniformGrid, KclL.T("时长与相册", "Playtime & Shots"), KclL.T("游戏时长 · 启动次数 · 截图相册", "Playtime · launches · screenshots"), "stats", KclUi.Good);
		AddTile(uniformGrid, KclL.T("迁移与隔离", "Migration & Isolation"), KclL.T("一键迁移包 · 独立 Java/内存/JVM", "Migration pack · per-instance config"), "migration", KclUi.Accent2);
		AddTile(uniformGrid, KclL.T("壁纸与外观", "Wallpaper"), KclL.T("图片/视频/系统壁纸 · 主题换色", "Image/video/system · theme colors"), "appearance", KclUi.Accent2);
		AddTile(uniformGrid, KclL.T("实验功能", "Experiments"), KclL.T("渲染模式 · 启动加速", "Render mode · startup"), "experiments", KclUi.Warn);
		AddTile(uniformGrid, KclL.T("下载与设置", "Settings"), KclL.T("下载源/线程 · 通用选项", "Download & general"), "settings", KclUi.Accent);
		stackPanel.Children.Add(uniformGrid);
		return Page(stackPanel);
	}

	private static void AddTile(Panel parent, string title, string desc, string key, Color color)
	{
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(KclUi.Label(title, 14.5, bold: true));
		TextBlock textBlock = KclUi.Label(desc, 10.6, bold: false, sub: true);
		textBlock.Margin = new Thickness(0.0, 2.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		Grid card = KclUi.GlassCard(stackPanel, 16.0, new Thickness(16.0, 12.0, 16.0, 13.0));
		card.Margin = new Thickness(0.0, 0.0, 10.0, 10.0);
		card.Cursor = Cursors.Hand;
		card.MouseEnter += delegate
		{
			card.Opacity = 0.9;
		};
		card.MouseLeave += delegate
		{
			card.Opacity = 1.0;
		};
		card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			KclHub.Open(key);
		};
		parent.Children.Add(card);
	}

	private static UIElement OverviewTiles()
	{
		UniformGrid obj = new UniformGrid
		{
			Columns = 3,
			Margin = new Thickness(-4.0, 0.0, -4.0, 0.0)
		};
		MemorySnapshot memorySnapshot = KclUtil.Memory();
		List<McInstance> list = KclUtil.Instances();
		obj.Children.Add(StatTile(KclL.T("物理内存", "Memory"), memorySnapshot.UsedGB.ToString("0.0") + " / " + memorySnapshot.TotalGB.ToString("0.0") + " GB", KclL.T("可用 ", "free ") + memorySnapshot.AvailGB.ToString("0.0") + " GB", KclUi.Accent));
		obj.Children.Add(StatTile(KclL.T("游戏实例", "Instances"), list.Count.ToString(), KclL.T("已添加的游戏目录", "across folders"), KclUi.Good));
		obj.Children.Add(StatTile(KclL.T("界面语言", "Language"), KclL.English ? "English" : "简体中文", KclL.T("工作台设置可切换", "Switch in sidebar"), KclUi.Warn));
		return obj;
	}

	private static UIElement StatTile(string title, string value, string sub, Color c)
	{
		StackPanel obj = new StackPanel
		{
			Children = { (UIElement)KclUi.Label(title, 10.8, bold: false, sub: true) }
		};
		TextBlock textBlock = KclUi.Label(value, 20.0, bold: true);
		textBlock.Margin = new Thickness(0.0, 2.0, 0.0, 2.0);
		obj.Children.Add(textBlock);
		obj.Children.Add(KclUi.Label(sub, 10.2, bold: false, sub: true));
		Grid grid = KclUi.GlassCard(obj, 16.0, new Thickness(14.0, 10.0, 14.0, 11.0), 32.0);
		grid.Margin = new Thickness(4.0);
		return grid;
	}

	public static UIElement BuildInstances()
	{
		StackPanel stackPanel = KclUi.PageStack();
		stackPanel.Children.Add(KclUi.Header(KclL.T("版本管理", "Instances"), KclL.T("搜索、卡片/列表视图、副本分组、修复标记与一键切换", "Search, card/list views, groups, repair flags & one-click switch")));
		string search = "";
		bool groupCopies = true;
		Border border = KclUi.InputBox("", KclL.T("搜索版本名 / 版本号…", "Search name / version…"));
		StackPanel host = new StackPanel();
		Action rebuild = null;
		rebuild = delegate
		{
			host.Children.Clear();
			List<McInstance> list = (from i in (from i in KclUtil.Instances()
					where string.IsNullOrWhiteSpace(search) || (i.Name ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 || (i.Info ?? "").IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0
					select i).ToList()
				orderby i == KclUtil.Selected descending, (!i.IsStar) ? 1 : 0, (groupCopies && IsCopy(i)) ? 1 : 0, i.Name ?? ""
				select i).ToList();
			if (list.Count == 0)
			{
				host.Children.Add(KclUi.Label(KclL.T("没有匹配的版本。", "No matching instances."), 12.5, bold: false, sub: true));
				return;
			}
			string text = null;
			foreach (McInstance item in list)
			{
				string text2 = ((!groupCopies) ? "" : (IsCopy(item) ? KclL.T("副本 / 测试副本", "Copies / test copies") : KclL.T("普通版本", "Regular")));
				if (!string.IsNullOrEmpty(text2) && text2 != text)
				{
					text = text2;
					TextBlock textBlock2 = KclUi.Label(text2, 11.0, bold: true, sub: true);
					textBlock2.Margin = new Thickness(2.0, 8.0, 0.0, 4.0);
					host.Children.Add(textBlock2);
				}
				host.Children.Add(BuildInstanceRow(item, _instanceListView));
			}
		};
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		border.Width = 260.0;
		border.HorizontalAlignment = HorizontalAlignment.Left;
		TextBox tb = FindTextBox(border);
		if (tb != null)
		{
			tb.TextChanged += delegate
			{
				search = tb.Text ?? "";
				rebuild();
			};
		}
		grid.Children.Add(border);
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		Border element = KclUi.Button(KclL.T("切换视图", "Switch view"), delegate
		{
			_instanceListView = !_instanceListView;
			KclHub.Open("instances", withAnim: false, rebuild: true);
		}, primary: false, 11.5, small: true);
		Border border2 = KclUi.Button(KclL.T("副本分组：开", "Group copies: on"), delegate
		{
			groupCopies = !groupCopies;
			rebuild();
		}, primary: false, 11.5, small: true);
		border2.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		stackPanel2.Children.Add(element);
		stackPanel2.Children.Add(border2);
		Grid.SetColumn(stackPanel2, 1);
		grid.Children.Add(stackPanel2);
		stackPanel.Children.Add(grid);
		HostSearch = border;
		rebuild();
		stackPanel.Children.Add(host);
		TextBlock textBlock = KclUi.Label(KclL.T("提示：点击「选择」会把该版本设为当前启动版本；带「需要修复」标记的版本建议在 PCL 原生页面执行文件补全。", "Tip: Select sets the active instance. Instances marked Repair may need file completion in PCL."), 10.6, bold: false, sub: true);
		textBlock.Margin = new Thickness(2.0, 10.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock);
		return Page(stackPanel);
	}

	private static bool IsCopy(McInstance ins)
	{
		try
		{
			string text = (ins.Name ?? "").ToLowerInvariant();
			string text2 = Path.Combine(ins.PathVersion ?? "", ins.Name ?? "").ToLowerInvariant();
			return text.Contains("副本") || text.Contains("copy") || text.Contains("test") || text2.Contains("复制") || text2.Contains("copy");
		}
		catch
		{
			return false;
		}
	}

	private static TextBox FindTextBox(DependencyObject root)
	{
		if (root == null)
		{
			return null;
		}
		if (root is TextBox result)
		{
			return result;
		}
		int num = 0;
		try
		{
			num = VisualTreeHelper.GetChildrenCount(root);
		}
		catch
		{
		}
		for (int i = 0; i < num; i++)
		{
			TextBox textBox = FindTextBox(VisualTreeHelper.GetChild(root, i));
			if (textBox != null)
			{
				return textBox;
			}
		}
		return null;
	}

	private static FrameworkElement BuildInstanceRow(McInstance ins, bool listView)
	{
		bool selected = ins == KclUtil.Selected;
		bool flag = false;
		try
		{
			flag = ((object)ins.State/*cast due to .constrained prefix*/).ToString().IndexOf("Error", StringComparison.OrdinalIgnoreCase) >= 0;
		}
		catch
		{
		}
		bool flag2 = IsCopy(ins);
		if (_instanceListView)
		{
			Grid grid = KclUi.GlassCard(new StackPanel
			{
				Children = 
				{
					(UIElement)KclUi.Label(ins.Name ?? "?", 13.5, bold: true),
					(UIElement)KclUi.Label(ins.Info + (selected ? ("  ·  " + KclL.T("当前", "Active")) : ""), 10.5, bold: false, sub: true)
				}
			}, 15.0, new Thickness(12.0, 9.0, 12.0, 9.0), 32.0);
			grid.Margin = new Thickness(0.0, 3.0, 8.0, 3.0);
			grid.Width = 240.0;
			grid.Cursor = Cursors.Hand;
			grid.MouseLeftButtonUp += delegate
			{
				if (!selected)
				{
					KclUtil.SelectInstance(ins);
					KclHub.Open("instances", withAnim: false, rebuild: true);
				}
			};
			return grid;
		}
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		StackPanel stackPanel = new StackPanel();
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel2.Children.Add(KclUi.Label(ins.Name ?? "?", 14.5, bold: true));
		if (ins.IsStar)
		{
			Border border = KclUi.Pill("★", KclUi.Warn, 9.5);
			border.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
			stackPanel2.Children.Add(border);
		}
		if (selected)
		{
			Border border2 = KclUi.Pill(KclL.T("当前", "Active"), KclUi.Good, 9.5);
			border2.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
			stackPanel2.Children.Add(border2);
		}
		if (flag)
		{
			Border border3 = KclUi.Pill(KclL.T("需要修复", "Repair"), KclUi.Bad, 9.5);
			border3.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
			stackPanel2.Children.Add(border3);
		}
		if (flag2)
		{
			Border border4 = KclUi.Pill(KclL.T("副本", "Copy"), KclUi.Accent2, 9.5);
			border4.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
			stackPanel2.Children.Add(border4);
		}
		stackPanel.Children.Add(stackPanel2);
		string text = ins.Info + (string.IsNullOrEmpty(ins.PathVersion) ? "" : ("  ·  " + Path.GetFileName((ins.PathVersion ?? "").TrimEnd('\\'))));
		stackPanel.Children.Add(KclUi.Label(text, 10.6, bold: false, sub: true));
		grid2.Children.Add(stackPanel);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (!selected)
		{
			stackPanel3.Children.Add(KclUi.Button(KclL.T("选择", "Select"), delegate
			{
				KclUtil.SelectInstance(ins);
				KclMotion.Toast(KclL.T("已切换到版本：", "Selected: ") + ins.Name);
				KclHub.Open("instances", withAnim: false, rebuild: true);
			}, primary: true, 11.0, small: true));
		}
		stackPanel3.Children.Add(Spacer(6.0));
		stackPanel3.Children.Add(KclUi.Button(KclL.T("启动", "Launch"), delegate
		{
			KclUtil.SelectInstance(ins);
			KclHub.Close();
			KclUtil.LaunchInstance(ins, autoJoinServer: false);
		}, primary: false, 11.0, small: true));
		stackPanel3.Children.Add(Spacer(6.0));
		stackPanel3.Children.Add(KclUi.Button(KclL.T("目录", "Folder"), delegate
		{
			KclUtil.OpenPath(ins.PathVersion);
		}, primary: false, 11.0, small: true));
		Grid.SetColumn(stackPanel3, 1);
		grid2.Children.Add(stackPanel3);
		Grid grid3 = KclUi.GlassCard(grid2, 15.0, new Thickness(14.0, 10.0, 14.0, 10.0), 32.0);
		grid3.Margin = new Thickness(0.0, 3.0, 0.0, 3.0);
		grid3.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
		{
			if (e.ClickCount >= 2 && !selected)
			{
				KclUtil.SelectInstance(ins);
				KclHub.Open("instances", withAnim: false, rebuild: true);
			}
		};
		return grid3;
	}

	private static Border Spacer(double w)
	{
		return new Border
		{
			Width = w,
			Background = Brushes.Transparent
		};
	}

	public static UIElement BuildLaunch()
	{
		List<McInstance> insts = KclUtil.Instances();
		StackPanel stackPanel = KclUi.PageStack();
		stackPanel.Children.Add(KclUi.Header(KclL.T("启动与内存", "Launch & Memory"), KclL.T("内存实时监控、版本隔离、自动进服、窗口标题与更多启动项", "RAM monitor, isolation, auto-join, window title and more")));
		if (insts.Count == 0)
		{
			stackPanel.Children.Add(KclUi.Label(KclL.T("没有可用版本。", "No instances available."), 12.5, bold: false, sub: true));
			return Page(stackPanel);
		}
		McInstance inst = KclUtil.Selected ?? insts[0];
		ComboBox combo = new ComboBox
		{
			Width = 280.0,
			HorizontalAlignment = HorizontalAlignment.Left,
			FontSize = 12.0
		};
		foreach (McInstance item in insts)
		{
			combo.Items.Add(item.Name ?? "?");
		}
		int num = insts.IndexOf(inst);
		combo.SelectedIndex = ((num >= 0) ? num : 0);
		bool switching = false;
		combo.SelectionChanged += delegate
		{
			if (!switching && combo.SelectedIndex >= 0 && combo.SelectedIndex < insts.Count)
			{
				switching = true;
				KclUtil.SelectInstance(insts[combo.SelectedIndex]);
				KclHub.Open("launch", withAnim: false, rebuild: true);
			}
		};
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(KclUi.Label(KclL.T("目标版本", "Target instance"), 11.0, bold: false, sub: true));
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(combo);
		stackPanel3.Children.Add(Spacer(10.0));
		stackPanel3.Children.Add(KclUi.Button(KclL.T("切换版本管理", "Manage"), delegate
		{
			KclHub.Open("instances");
		}, primary: false, 11.0, small: true));
		stackPanel2.Children.Add(stackPanel3);
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel2, 18.0, new Thickness(16.0, 12.0, 16.0, 12.0)));
		KclUi.AddGap(stackPanel, 12.0);
		int ramType = 2;
		int ramCustom = 15;
		try
		{
			ramType = Settings.Get<int>("VersionRamType", inst);
			ramCustom = Settings.Get<int>("VersionRamCustom", inst);
		}
		catch
		{
		}
		int num2 = 0;
		int v = 15;
		try
		{
			num2 = Settings.Get<int>("LaunchRamType", (McInstance)null);
			v = Settings.Get<int>("LaunchRamCustom", (McInstance)null);
		}
		catch
		{
		}
		double ramGB = KclUtil.GetRamGB(inst);
		StackPanel stackPanel4 = new StackPanel();
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(KclUi.Label(KclL.T("内存分配", "Memory allocation"), 15.0, bold: true));
		TextBlock element = KclUi.Label(KclL.T("本版本预计分配 ", "Allocated ") + ramGB.ToString("0.0") + " GB", 12.5, bold: true);
		Grid.SetColumn(element, 1);
		grid.Children.Add(element);
		stackPanel4.Children.Add(grid);
		KclUi.AddGap(stackPanel4, 8.0);
		FrameworkElement element2 = BuildMemoryBar(ramGB, inst);
		stackPanel4.Children.Add(element2);
		KclUi.AddGap(stackPanel4, 10.0);
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		List<Border> typeBtns = new List<Border>();
		Action<int> refreshType = delegate(int t)
		{
			for (int i = 0; i < typeBtns.Count; i++)
			{
				bool flag3 = i == t;
				typeBtns[i].Background = (flag3 ? new SolidColorBrush(Color.FromArgb(204, 45, 122, 238)) : new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue)));
			}
		};
		for (int num3 = 0; num3 < 3; num3++)
		{
			int tid = num3;
			Border border = KclUi.Button(KclL.T(RamTypes[num3], num3 switch
			{
				1 => "Auto", 
				0 => "Follow global", 
				_ => "Custom", 
			}), delegate
			{
				ramType = tid;
				try
				{
					Settings.Set("VersionRamType", (object)tid, inst);
				}
				catch
				{
				}
				refreshType(tid);
				KclHub.Open("launch", withAnim: false, rebuild: true);
			}, primary: false, 11.5, small: true);
			typeBtns.Add(border);
			border.Margin = new Thickness(0.0, 0.0, 8.0, 0.0);
			stackPanel5.Children.Add(border);
		}
		refreshType(ramType);
		stackPanel4.Children.Add(stackPanel5);
		KclUi.AddGap(stackPanel4, 8.0);
		if (ramType == 1)
		{
			double num4 = DecodeRam(ramCustom);
			StackPanel stackPanel6 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			Border element3 = KclUi.Button("−", delegate
			{
				ramCustom = Math.Max(0, ramCustom - 1);
				try
				{
					Settings.Set("VersionRamCustom", (object)ramCustom, inst);
				}
				catch
				{
				}
				KclHub.Open("launch", withAnim: false, rebuild: true);
			}, primary: false, 13.0, small: true);
			TextBlock textBlock = KclUi.Label(num4.ToString("0.0") + " GB", 15.0, bold: true);
			textBlock.Margin = new Thickness(12.0, 0.0, 12.0, 0.0);
			textBlock.VerticalAlignment = VerticalAlignment.Center;
			Border element4 = KclUi.Button("+", delegate
			{
				ramCustom = Math.Min(41, ramCustom + 1);
				try
				{
					Settings.Set("VersionRamCustom", (object)ramCustom, inst);
				}
				catch
				{
				}
				KclHub.Open("launch", withAnim: false, rebuild: true);
			}, primary: false, 13.0, small: true);
			stackPanel6.Children.Add(element3);
			stackPanel6.Children.Add(textBlock);
			stackPanel6.Children.Add(element4);
			stackPanel4.Children.Add(KclUi.SettingRow(KclL.T("自定义内存（每格按 PCL 档位）", "Custom RAM"), KclL.T("自动会按模组数量与可用内存计算；自定义可逐格微调。", "Auto derives from mod count and free RAM; custom steps through PCL levels."), stackPanel6, wrapControl: true));
		}
		else
		{
			string text = ((ramType == 2) ? (KclL.T("跟随全局设置：全局类型 ", "Global type ") + KclL.T(RamTypes[Math.Min(2, Math.Max(0, num2))], (num2 == 1) ? "Custom" : "Auto") + "  ·  " + ((num2 == 1) ? (DecodeRam(v).ToString("0.0") + " GB") : "")) : KclL.T("自动分配：已按当前实例模组数量与系统剩余内存估算。", "Auto: estimated from mod count and free memory."));
			stackPanel4.Children.Add(KclUi.Label(text, 11.0, bold: false, sub: true));
		}
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel4, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);

		// ---------- 内存占用实时曲线
		{
			var memCard = new StackPanel();
			memCard.Children.Add(KclUi.Label(KclL.T("内存占用曲线（实时）", "Memory usage curve (live)"), 15.0, true));
			var memSub = KclUi.Label(KclL.T("每秒采样一次：游戏运行时显示 Java 进程占用，未运行时显示系统已用内存；保留最近 60 秒。", "Sampled every second: Java process memory while playing, otherwise system used memory; last 60 seconds."), 10.6, false, true);
			memCard.Children.Add(memSub);
			KclUi.AddGap(memCard, 6);
			const double CW = 520.0, CH = 86.0;
			var chart = new Border
			{
				Width = CW, Height = CH, CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Left,
				Background = KclUi.B(0x22, 0x08, 0x12, 0x28), BorderBrush = KclUi.B(0x30, 0xFF, 0xFF, 0xFF), BorderThickness = new Thickness(1),
				Padding = new Thickness(4)
			};
			var canvas = new Canvas { Width = CW - 8, Height = CH - 8, ClipToBounds = true };
			var line = new System.Windows.Shapes.Polyline { Stroke = new SolidColorBrush(KclUi.Accent2), StrokeThickness = 2.0, StrokeLineJoin = PenLineJoin.Round };
			canvas.Children.Add(line);
			chart.Child = canvas;
			memCard.Children.Add(chart);
			var memNow = KclUi.Label("", 11.2, true);
			memNow.Margin = new Thickness(0, 5, 0, 0);
			memCard.Children.Add(memNow);
			var samples = new List<double>();
			Action sampleMem = () =>
			{
				try
				{
					double val; string label;
					Process bestJava = null;
					foreach (string pn in new[] { "javaw", "java" })
					{
						foreach (var p in Process.GetProcessesByName(pn))
						{
							try
							{
								if (bestJava == null || p.WorkingSet64 > bestJava.WorkingSet64) { if (bestJava != null) bestJava.Dispose(); bestJava = p; }
								else p.Dispose();
							}
							catch { }
						}
					}
					if (bestJava != null)
					{
						val = bestJava.WorkingSet64 / 1073741824.0;
						label = KclL.T("Java 游戏进程占用：", "Java process: ") + val.ToString("0.00") + " GB";
						try { bestJava.Dispose(); } catch { }
					}
					else
					{
						var mi = KclUtil.Memory();
						val = Math.Max(0.0, mi.TotalGB - mi.AvailGB);
						label = KclL.T("系统已用内存：", "System used: ") + val.ToString("0.00") + " / " + mi.TotalGB.ToString("0.0") + " GB";
					}
					samples.Add(val);
					if (samples.Count > 60) samples.RemoveAt(0);
					memNow.Text = label;
					double maxV = Math.Max(1.0, samples.Max() * 1.15);
					double w = CW - 8, h = CH - 8;
					var pts = new PointCollection();
					int n = samples.Count;
					for (int i = 0; i < n; i++)
					{
						double x = n <= 1 ? 0 : i * w / (n - 1);
						double y = h - Math.Min(1.0, samples[i] / maxV) * (h - 4);
						pts.Add(new Point(x, y));
					}
					line.Points = pts;
				}
				catch { }
			};
			sampleMem();
			var memTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
			memTimer.Tick += delegate { sampleMem(); };
			chart.Loaded += delegate { try { memTimer.Start(); sampleMem(); } catch { } };
			chart.Unloaded += delegate { try { memTimer.Stop(); } catch { } };
			stackPanel.Children.Add(KclUi.GlassCard(memCard, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
			KclUi.AddGap(stackPanel, 12.0);
		}

		// ---------- JVM 参数推荐
		{
			var jvm = new StackPanel();
			jvm.Children.Add(KclUi.Label(KclL.T("JVM 参数推荐", "Recommended JVM arguments"), 15.0, true));
			jvm.Children.Add(KclUi.Label(KclL.T("一键写入当前实例的 JVM 参数（PCL 原生设置的「JVM 参数」项），适合整合包降 GC 卡顿。", "One-click apply to this instance's native PCL JVM arguments."), 10.6, false, true));
			string curJvm = "";
			try { curJvm = Settings.Get<string>("VersionAdvanceJvm", inst) ?? ""; } catch { }
			var curLbl = KclUi.Label(KclL.T("当前参数：", "Current: ") + (string.IsNullOrWhiteSpace(curJvm) ? KclL.T("未设置（使用 PCL 默认）", "Not set (PCL default)") : curJvm), 10.6, false, true);
			curLbl.Margin = new Thickness(0, 6, 0, 4);
			curLbl.TextWrapping = TextWrapping.Wrap;
			jvm.Children.Add(curLbl);
			KclUi.AddGap(jvm, 4);
			foreach (var preset in JvmAdvisor.Presets())
			{
				var p = preset;
				var row = new Grid { Margin = new Thickness(0, 4, 0, 4) };
				row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
				row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
				var l = new StackPanel();
				l.Children.Add(KclUi.Label(p.Name, 12.5, true));
				l.Children.Add(KclUi.Label(p.Desc, 10.4, false, true));
				l.Children.Add(KclUi.Label(p.Args, 9.7, false, true));
				row.Children.Add(l);
				var apply = KclUi.Button(KclL.T("一键应用", "Apply"), delegate
				{
					try
					{
						Settings.Set("VersionAdvanceJvm", (object)p.Args, inst);
						KclMotion.Toast(KclL.T("已应用 JVM 参数：", "Applied JVM preset: ") + p.Name);
						KclHub.Open("launch", withAnim: false, rebuild: true);
					}
					catch (Exception ex) { KclMotion.Toast(KclL.T("应用失败：", "Apply failed: ") + ex.Message, true); }
				}, false, 11.2, true);
				apply.VerticalAlignment = VerticalAlignment.Center;
				Grid.SetColumn(apply, 1);
				row.Children.Add(apply);
				jvm.Children.Add(row);
				jvm.Children.Add(KclUi.Divider(2));
			}
			var clearRow = new StackPanel { Orientation = Orientation.Horizontal };
			clearRow.Children.Add(KclUi.Button(KclL.T("清空该实例 JVM 参数", "Clear JVM args"), delegate
			{
				try { Settings.Set("VersionAdvanceJvm", (object)"", inst); KclMotion.Toast(KclL.T("已清空该实例 JVM 参数", "JVM args cleared")); KclHub.Open("launch", withAnim: false, rebuild: true); } catch { }
			}, false, 11.0, true));
			jvm.Children.Add(clearRow);
			stackPanel.Children.Add(KclUi.GlassCard(jvm, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
			KclUi.AddGap(stackPanel, 12.0);
		}

		StackPanel stackPanel7 = new StackPanel();
		stackPanel7.Children.Add(KclUi.Label(KclL.T("更多启动选项", "More launch options"), 15.0, bold: true));
		KclUi.AddGap(stackPanel7, 6.0);
		bool indie = false;
		bool value = false;
		bool flag = true;
		bool flag2 = true;
		string server = "";
		string title = "";
		try
		{
			indie = Settings.Get<bool>("VersionArgumentIndieV2", inst);
			server = Settings.Get<string>("VersionServerEnter", inst) ?? "";
			title = Settings.Get<string>("VersionArgumentTitle", inst) ?? "";
			value = Settings.Get<int>("VersionRamOptimize", inst) != 0;
		}
		catch
		{
		}
		flag = KclStore.GetBool("LaunchCheckDeps", def: true);
		flag2 = KclStore.GetBool("DownloadAutoDeps", def: true);
		stackPanel7.Children.Add(KclUi.Divider());
		stackPanel7.Children.Add(KclUi.SettingRow(KclL.T("版本隔离", "Version isolation"), KclL.T("开启后该版本使用独立的 mods、存档与配置目录。", "Keep mods, saves and configs separate for this instance."), KclUi.Toggle(indie, delegate(bool flag3)
		{
			try
			{
				Settings.Set("VersionArgumentIndieV2", (object)flag3, inst);
			}
			catch
			{
			}
			KclMotion.Toast(flag3 ? KclL.T("已开启版本隔离（下次启动生效）", "Isolation on (next launch)") : KclL.T("已关闭版本隔离（下次启动生效）", "Isolation off (next launch)"));
		})));
		stackPanel7.Children.Add(KclUi.Divider());
		Border border2 = KclUi.InputBox(server, "play.example.com:25565", password: false, 250.0);
		TextBox sTb = FindTextBox(border2);
		if (sTb != null)
		{
			sTb.LostKeyboardFocus += delegate
			{
				try
				{
					Settings.Set("VersionServerEnter", (object)(sTb.Text ?? "").Trim(), inst);
				}
				catch
				{
				}
			};
		}
		stackPanel7.Children.Add(KclUi.SettingRow(KclL.T("自动进入服务器", "Auto-join server"), KclL.T("留空则不自动进服；前缀放入游戏参数，由 Minecraft 自行连接。", "Empty disables auto-join."), border2));
		Border border3 = KclUi.InputBox(title, KclL.T("例如：KCL PRO - {name}", "e.g. KCL PRO - {name}"), password: false, 250.0);
		TextBox tTb = FindTextBox(border3);
		if (tTb != null)
		{
			tTb.LostKeyboardFocus += delegate
			{
				try
				{
					Settings.Set("VersionArgumentTitle", (object)(tTb.Text ?? "").Trim(), inst);
				}
				catch
				{
				}
			};
		}
		stackPanel7.Children.Add(KclUi.SettingRow(KclL.T("游戏窗口标题", "Game window title"), KclL.T("留空使用 PCL 默认标题。", "Empty uses default."), border3));
		stackPanel7.Children.Add(KclUi.SettingRow(KclL.T("启动前内存优化", "Pre-launch memory optimization"), KclL.T("通过 PCL 的版本级开关在启动前尝试压缩工作集。", "Uses PCL's per-instance flag."), KclUi.Toggle(value, delegate(bool flag3)
		{
			try
			{
				Settings.Set("VersionRamOptimize", (object)(flag3 ? 1 : 0), inst);
			}
			catch
			{
			}
		})));
		stackPanel7.Children.Add(KclUi.SettingRow(KclL.T("启动前检查依赖", "Check dependencies"), KclL.T("KCL 扩展：在下载/启动前提醒并检查必需前置。", "KCL: check required dependencies before launch/download."), KclUi.Toggle(flag, delegate(bool flag3)
		{
			KclStore.Set("LaunchCheckDeps", flag3);
		})));
		stackPanel7.Children.Add(KclUi.SettingRow(KclL.T("自动补全前置 Mod", "Auto-fill prerequisites"), KclL.T("下载 Mod 时自动提示并补齐必需前置。", "Prompt and install required prerequisites when downloading mods."), KclUi.Toggle(flag2, delegate(bool flag3)
		{
			KclStore.Set("DownloadAutoDeps", flag3);
		})));
		stackPanel7.Children.Add(KclUi.Divider());
		StackPanel stackPanel8 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		stackPanel8.Children.Add(KclUi.Button(KclL.T("保存并启动游戏", "Save & Launch"), delegate
		{
			try
			{
				Settings.Set("VersionArgumentIndieV2", (object)indie, inst);
				Settings.Set("VersionServerEnter", (object)((sTb != null) ? sTb.Text : (server ?? "")).Trim(), inst);
				Settings.Set("VersionArgumentTitle", (object)((tTb != null) ? tTb.Text : (title ?? "")).Trim(), inst);
			}
			catch
			{
			}
			KclHub.Close();
			KclUtil.LaunchInstance(inst);
		}, primary: true));
		stackPanel8.Children.Add(Spacer(8.0));
		stackPanel8.Children.Add(KclUi.Button(KclL.T("以管理员身份重启启动器", "Restart launcher as admin"), delegate
		{
			try
			{
				Process.Start(new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName)
				{
					UseShellExecute = true,
					Verb = "runas"
				});
				try
				{
					Application.Current.Shutdown();
				}
				catch
				{
				}
			}
			catch (Exception ex)
			{
				KclMotion.Toast(KclL.T("已取消或失败：", "Cancelled or failed: ") + KclUtil.CleanError(ex), error: true);
			}
		}, primary: false, 11.5, small: true));
		stackPanel8.Children.Add(Spacer(8.0));
		stackPanel8.Children.Add(KclUi.Button(KclL.T("打开版本目录", "Open instance folder"), delegate
		{
			KclUtil.OpenPath(inst.PathVersion);
		}, primary: false, 11.5, small: true));
		stackPanel7.Children.Add(stackPanel8);
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel7, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		TextBlock textBlock2 = KclUi.Label(KclL.T("提示：管理员权限需要重启启动器本身；自动进入服务器使用 Minecraft 的 --quickPlayMultiplayer 参数。", "Admin requires restarting the launcher; auto-join uses --quickPlayMultiplayer."), 10.5, bold: false, sub: true);
		textBlock2.Margin = new Thickness(2.0, 8.0, 0.0, 0.0);
		stackPanel.Children.Add(textBlock2);
		return Page(stackPanel);
	}

	private static FrameworkElement BuildMemoryBar(double gameGB, McInstance inst)
	{
		MemorySnapshot memorySnapshot = KclUtil.Memory();
		Grid grid = new Grid();
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(18.0)
		});
		grid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Border border = new Border
		{
			CornerRadius = new CornerRadius(9.0),
			Background = new SolidColorBrush(Color.FromArgb(58, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			ClipToBounds = true,
			BorderBrush = new SolidColorBrush(Color.FromArgb(85, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
			BorderThickness = new Thickness(1.0)
		};
		Grid grid2 = new Grid();
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(Math.Max(0.02, memorySnapshot.UsedGB / Math.Max(1.0, memorySnapshot.TotalGB)), GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(Math.Max(0.02, memorySnapshot.AvailGB / Math.Max(1.0, memorySnapshot.TotalGB)), GridUnitType.Star)
		});
		Border element = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(184, 58, 123, 216))
		};
		Border element2 = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(40, byte.MaxValue, byte.MaxValue, byte.MaxValue))
		};
		Grid.SetColumn(element2, 1);
		grid2.Children.Add(element);
		grid2.Children.Add(element2);
		border.Child = grid2;
		grid.Children.Add(border);
		Grid grid3 = new Grid
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		};
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid3.Children.Add(KclUi.Label(KclL.T("已用 ", "Used ") + memorySnapshot.UsedGB.ToString("0.0") + " GB  ·  " + KclL.T("游戏分配 ", "Game ") + gameGB.ToString("0.0") + " GB  ·  " + KclL.T("剩余可用 ", "Free ") + memorySnapshot.AvailGB.ToString("0.0") + " GB  /  " + KclL.T("共 ", "Total ") + memorySnapshot.TotalGB.ToString("0.0") + " GB", 10.7, bold: false, sub: true));
		TextBlock textBlock = KclUi.Label("", 10.7, bold: true);
		Grid.SetColumn(textBlock, 1);
		grid3.Children.Add(textBlock);
		if (gameGB > memorySnapshot.AvailGB)
		{
			textBlock.Text = KclL.T("超出可用内存，将使用虚拟内存", "Exceeds free RAM — paging may be used");
			textBlock.Foreground = new SolidColorBrush(KclUi.Bad);
		}
		else
		{
			textBlock.Text = KclL.T("内存充足", "Enough memory");
			textBlock.Foreground = new SolidColorBrush(KclUi.Good);
		}
		Grid.SetRow(grid3, 1);
		grid.Children.Add(grid3);
		return grid;
	}

	private static double DecodeRam(int v)
	{
		if (v <= 12)
		{
			return (double)v * 0.1 + 0.3;
		}
		if (v <= 25)
		{
			return (double)(v - 12) * 0.5 + 1.5;
		}
		if (v <= 33)
		{
			return (double)(v - 25) * 1.0 + 8.0;
		}
		return (double)(v - 33) * 2.0 + 16.0;
	}

	public static UIElement BuildAppearance()
	{
		StackPanel stackPanel = KclUi.PageStack();
		stackPanel.Children.Add(KclUi.Header(KclL.T("壁纸与外观", "Wallpaper & Appearance"), KclL.T("自定义图片 / 视频 / 跟随 Windows 壁纸，背景材质、性能与显示选项", "Image, video, system wallpaper, material and performance")));
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(KclUi.Label(KclL.T("启动器壁纸", "Launcher wallpaper"), 15.0, bold: true));
		stackPanel2.Children.Add(KclUi.Label(KclL.T("当前样式：", "Current: ") + WallpaperPro.CurrentLabel + ((KclStore.GetBool("DynamicPaused") && WallpaperPro.IsDynamicMode) ? KclL.T("（已暂停）", " (paused)") : ""), 11.0, bold: false, sub: true));
		KclUi.AddGap(stackPanel2, 8.0);
		WrapPanel wrapPanel = new WrapPanel();
		wrapPanel.Children.Add(KclUi.Button(KclL.T("选择图片壁纸", "Choose image"), delegate
		{
			WallpaperPro.PickImage();
		}, primary: true, 12.0));
		wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("选择视频壁纸", "Choose video"), delegate
		{
			WallpaperPro.PickVideo();
		}, primary: true, 12.0), 8.0));
		wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("选择 GIF 动图", "Choose GIF"), delegate
		{
			WallpaperPro.PickGif();
		}, primary: false, 12.0), 8.0));
		wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("内置壁纸 · 林间栈桥", "Built-in · Bridge"), delegate
		{
			WallpaperPro.UseBuiltInBridge();
		}, primary: false, 12.0), 8.0));
		wrapPanel.Children.Add(KclUi.Button(KclL.T("跟随 Windows 壁纸", "Use Windows wallpaper"), delegate
		{
			WallpaperPro.UseSystemWallpaper();
		}, primary: false, 12.0));
		wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("恢复默认壁纸", "Reset default"), delegate
		{
			WallpaperPro.ResetDefault();
		}, primary: false, 12.0), 8.0));
		stackPanel2.Children.Add(wrapPanel);
		KclUi.AddGap(stackPanel2, 10.0);
		int num = KclStore.GetInt("WallpaperFit");
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = Orientation.Horizontal
		};
		string[] array = new string[3]
		{
			KclL.T("填充裁切", "Fill"),
			KclL.T("完整显示", "Fit"),
			KclL.T("拉伸铺满", "Stretch")
		};
		for (int num2 = 0; num2 < 3; num2++)
		{
			int fid = num2;
			Border border = KclUi.Button(array[num2], delegate
			{
				KclStore.Set("WallpaperFit", fid);
				WallpaperPro.ApplyFitFromSettings();
			}, primary: false, 11.3, small: true);
			if (fid == num)
			{
				border.Background = new SolidColorBrush(Color.FromArgb(204, 45, 122, 238));
			}
			border.Margin = new Thickness(0.0, 0.0, 7.0, 0.0);
			stackPanel3.Children.Add(border);
		}
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("壁纸自适应方式", "Wallpaper fit"), KclL.T("填充裁切会保持比例铺满；完整显示保留整张图；拉伸铺满会改变比例。", "Fill crops, Fit shows all, Stretch distorts."), stackPanel3, wrapControl: true));
		stackPanel2.Children.Add(KclUi.Divider());
		int opacity = KclStore.GetInt("WallpaperOpacity", 100);
		StackPanel stackPanel4 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock = KclUi.Label(opacity + "%", 12.5, bold: true);
		textBlock.MinWidth = 46.0;
		textBlock.Margin = new Thickness(6.0, 0.0, 6.0, 0.0);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		stackPanel4.Children.Add(KclUi.Button("−", delegate
		{
			opacity = Math.Max(20, opacity - 10);
			KclStore.Set("WallpaperOpacity", opacity);
			WallpaperPro.ApplyFitFromSettings();
			KclHub.Open("appearance", withAnim: false, rebuild: true);
		}, primary: false, 12.0, small: true));
		stackPanel4.Children.Add(textBlock);
		stackPanel4.Children.Add(KclUi.Button("+", delegate
		{
			opacity = Math.Min(100, opacity + 10);
			KclStore.Set("WallpaperOpacity", opacity);
			WallpaperPro.ApplyFitFromSettings();
			KclHub.Open("appearance", withAnim: false, rebuild: true);
		}, primary: false, 12.0, small: true));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("背景不透明度", "Wallpaper opacity"), KclL.T("只影响壁纸层，不影响前方液态玻璃卡片。", "Only affects the wallpaper layer."), stackPanel4, wrapControl: true));
		double blur = KclStore.GetDouble("WallpaperBlur");
		StackPanel stackPanel5 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center
		};
		TextBlock textBlock2 = KclUi.Label(blur.ToString("0"), 12.5, bold: true);
		textBlock2.MinWidth = 36.0;
		textBlock2.Margin = new Thickness(6.0, 0.0, 6.0, 0.0);
		textBlock2.VerticalAlignment = VerticalAlignment.Center;
		stackPanel5.Children.Add(KclUi.Button("−", delegate
		{
			blur = Math.Max(0.0, blur - 2.0);
			KclStore.Set("WallpaperBlur", blur);
			WallpaperPro.ApplyFitFromSettings();
			KclHub.Open("appearance", withAnim: false, rebuild: true);
		}, primary: false, 12.0, small: true));
		stackPanel5.Children.Add(textBlock2);
		stackPanel5.Children.Add(KclUi.Button("+", delegate
		{
			blur = Math.Min(20.0, blur + 2.0);
			KclStore.Set("WallpaperBlur", blur);
			WallpaperPro.ApplyFitFromSettings();
			KclHub.Open("appearance", withAnim: false, rebuild: true);
		}, primary: false, 12.0, small: true));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("背景模糊", "Background blur"), KclL.T("0 为关闭；增大后像磨砂玻璃一样柔化壁纸。", "0 disables; higher softens wallpaper."), stackPanel5, wrapControl: true));
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel2, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		StackPanel livePanel = new StackPanel();
		livePanel.Children.Add(KclUi.Label(KclL.T("动态壁纸库", "Live wallpaper library"), 15.0, bold: true));
		livePanel.Children.Add(KclUi.Label(KclL.T("内置 6 款循环动态壁纸：千咲工具箱同款 3 款（星丝揽月 / 基石 / 木偶·桑多涅）+ 3 款循环视频（伊织 / 星瞳 / 手绘线稿），默认「星瞳」；点击缩略图立即切换，也支持本地视频 / GIF 或托盘右键开关。", "6 looping built-in wallpapers: 3 from 千咲工具箱 + 3 MP4 loops (Iori, Star Eyes, Sketch). Default is Star Eyes; click a poster to apply."), 10.9, bold: false, sub: true));
		KclUi.AddGap(livePanel, 8.0);
		WrapPanel liveWrap = new WrapPanel();
		string wpMode = KclStore.GetString("WallpaperMode", "default");
		string wpPath = KclStore.GetString("WallpaperPath");
		Color[] liveAccent = new Color[6]
		{
			Color.FromRgb(126, 170, 255),
			Color.FromRgb(255, 206, 128),
			Color.FromRgb(255, 128, 184),
			Color.FromRgb(255, 186, 140),
			Color.FromRgb(88, 222, 216),
			Color.FromRgb(206, 214, 232)
		};
		for (int li = 0; li < WallpaperPro.LiveKeys.Length; li++)
		{
			string liveKey = WallpaperPro.LiveKeys[li];
			bool liveSelected = wpMode == "live" && wpPath == liveKey;
			Border liveCard = new Border
			{
				Width = 208.0,
				Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
				CornerRadius = new CornerRadius(14.0),
				Padding = new Thickness(9.0, 9.0, 9.0, 10.0),
				Cursor = Cursors.Hand,
				Background = (liveSelected ? new SolidColorBrush(Color.FromArgb(64, liveAccent[li].R, liveAccent[li].G, liveAccent[li].B)) : new SolidColorBrush(Color.FromArgb(30, byte.MaxValue, byte.MaxValue, byte.MaxValue))),
				BorderBrush = new SolidColorBrush(liveSelected ? Color.FromArgb(240, liveAccent[li].R, liveAccent[li].G, liveAccent[li].B) : Color.FromArgb(75, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BorderThickness = new Thickness(liveSelected ? 1.6 : 1.0)
			};
			StackPanel liveSp = new StackPanel();
			BitmapSource poster = WallpaperPro.LivePosterSource(liveKey);
			if (poster != null)
			{
				Border posterHost = new Border
				{
					Height = 102.0,
					CornerRadius = new CornerRadius(10.0),
					ClipToBounds = true,
					Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
					Background = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0))
				};
				posterHost.Child = new Image
				{
					Source = poster,
					Stretch = Stretch.UniformToFill
				};
				liveSp.Children.Add(posterHost);
			}
			StackPanel liveTitle = new StackPanel { Orientation = Orientation.Horizontal };
			Border liveDot = new Border
			{
				Width = 10.0, Height = 10.0, CornerRadius = new CornerRadius(5.0),
				Background = new SolidColorBrush(liveAccent[li]),
				Margin = new Thickness(0.0, 0.0, 7.0, 0.0), VerticalAlignment = VerticalAlignment.Center
			};
			liveTitle.Children.Add(liveDot);
			TextBlock liveName = KclUi.Label(WallpaperPro.LiveName(liveKey), 12.6, bold: true, sub: false, wrap: false);
			liveName.VerticalAlignment = VerticalAlignment.Center;
			liveTitle.Children.Add(liveName);
			liveSp.Children.Add(liveTitle);
			TextBlock liveSub = KclUi.Label(WallpaperPro.LiveSubtitle(liveKey), 10.3, bold: false, sub: true);
			liveSub.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
			liveSp.Children.Add(liveSub);
			liveCard.Child = liveSp;
			liveCard.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
			{
				e.Handled = true;
				WallpaperPro.SetLivePreset(liveKey);
			};
			liveWrap.Children.Add(liveCard);
		}
		livePanel.Children.Add(liveWrap);
		livePanel.Children.Add(KclUi.Divider());
		livePanel.Children.Add(KclUi.SettingRow(KclL.T("动态壁纸播放", "Dynamic wallpaper"), KclL.T("关闭后保留当前帧作为静态壁纸，再次开启即可恢复；托盘右键菜单也可以一键切换。", "Turn off to keep the current frame; resume anytime. Also toggle from the tray menu."), KclUi.Toggle(!KclStore.GetBool("DynamicPaused", false), delegate(bool v)
		{
			KclStore.Set("DynamicPaused", !v);
			WallpaperPro.ApplyPerformanceMode();
			KclHub.ShowToast(v ? KclL.T("已开启动态壁纸", "Dynamic wallpaper on") : KclL.T("已暂停动态壁纸（保留当前帧）", "Dynamic wallpaper paused"));
		})));
		stackPanel.Children.Add(KclUi.GlassCard(livePanel, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		StackPanel stackPanel6 = new StackPanel();
		stackPanel6.Children.Add(KclUi.Label(KclL.T("液态玻璃主题工坊", "Liquid glass theme workshop"), 15.0, bold: true));
		stackPanel6.Children.Add(KclUi.Label(KclL.T("切换实时液态玻璃的染色与高光，不影响壁纸；6 套预设 + 任意 #RRGGBB 自定义主色；动态壁纸使用下方「动态壁纸库」（千咲工具箱同款循环视频），默认壁纸随安装包内置。", "Changes liquid-glass tint only. 6 presets + custom #RRGGBB. Dynamic wallpaper uses “Choose video” above."), 10.9, bold: false, sub: true));
		KclUi.AddGap(stackPanel6, 9.0);
		WrapPanel wrapPanel2 = new WrapPanel();
		Color[] array2 = new Color[6]
		{
			Color.FromRgb(byte.MaxValue, 178, 92),
			Color.FromRgb(75, 147, 216),
			Color.FromRgb(227, 166, 188),
			Color.FromRgb(79, 191, 174),
			Color.FromRgb(84, 190, 146),
			Color.FromRgb(146, 118, 224)
		};
		int theme = KclProTools.Theme;
		for (int num3 = 0; num3 < KclProTools.ThemePresetNames.Length; num3++)
		{
			int idx = num3;
			bool flag = theme == num3;
			Border border2 = new Border
			{
				CornerRadius = new CornerRadius(12.0),
				Padding = new Thickness(10.0, 6.0, 12.0, 7.0),
				Margin = new Thickness(0.0, 0.0, 7.0, 7.0),
				Cursor = Cursors.Hand,
				Background = (flag ? new SolidColorBrush(Color.FromArgb(204, 45, 122, 238)) : new SolidColorBrush(Color.FromArgb(46, byte.MaxValue, byte.MaxValue, byte.MaxValue))),
				BorderBrush = new SolidColorBrush(flag ? Color.FromArgb(240, byte.MaxValue, byte.MaxValue, byte.MaxValue) : Color.FromArgb(85, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BorderThickness = new Thickness(1.0)
			};
			StackPanel stackPanel7 = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				VerticalAlignment = VerticalAlignment.Center
			};
			Border element = new Border
			{
				Width = 12.0,
				Height = 12.0,
				CornerRadius = new CornerRadius(6.0),
				Background = new SolidColorBrush(array2[Math.Min(num3, array2.Length - 1)]),
				BorderBrush = new SolidColorBrush(Color.FromArgb(204, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BorderThickness = new Thickness(1.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			stackPanel7.Children.Add(element);
			TextBlock textBlock3 = KclUi.Label(KclProTools.ThemePresetNames[num3], 11.4, bold: true, sub: false, wrap: false);
			textBlock3.VerticalAlignment = VerticalAlignment.Center;
			stackPanel7.Children.Add(textBlock3);
			border2.Child = stackPanel7;
			border2.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e)
			{
				e.Handled = true;
				KclProTools.ApplyTheme(idx);
				KclHub.ShowToast(KclL.T("已切换玻璃主题：", "Theme: ") + KclProTools.ThemePresetNames[idx]);
				KclHub.Open("appearance", withAnim: false, rebuild: true);
			};
			wrapPanel2.Children.Add(border2);
		}
		stackPanel6.Children.Add(wrapPanel2);
		WrapPanel wrapPanel3 = new WrapPanel
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		};
		Border border3 = KclUi.InputBox(KclProTools.CustomThemeHex, "#6CB8FF", password: false, 130.0);
		TextBox hexTb = FindTextBox(border3);
		wrapPanel3.Children.Add(border3);
		Border border4 = KclUi.Button(KclL.T("应用自定义主色", "Apply custom color"), delegate
		{
			string text = ((hexTb != null) ? (hexTb.Text ?? "").Trim() : "");
			if (string.IsNullOrEmpty(text))
			{
				text = KclProTools.CustomThemeHex;
			}
			if (!KclProTools.ApplyCustomHex(text))
			{
				KclHub.ShowToast(KclL.T("颜色格式无效，请输入 #RRGGBB（如 #6CB8FF）", "Invalid color, use #RRGGBB"), error: true);
			}
			else
			{
				KclHub.ShowToast(KclL.T("已应用自定义液态玻璃主色：", "Custom theme applied: ") + text);
				KclHub.Open("appearance", withAnim: false, rebuild: true);
			}
		}, primary: true, 11.4, small: true);
		border4.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		border4.VerticalAlignment = VerticalAlignment.Center;
		wrapPanel3.Children.Add(border4);
		Border border5 = KclUi.Button(KclL.T("恢复壁纸原色", "Reset to wallpaper colors"), delegate
		{
			KclProTools.ApplyTheme(0);
			KclHub.ShowToast(KclL.T("已恢复壁纸原色主题", "Reset to wallpaper palette"));
			KclHub.Open("appearance", withAnim: false, rebuild: true);
		}, primary: false, 11.4, small: true);
		border5.Margin = new Thickness(7.0, 0.0, 0.0, 0.0);
		border5.VerticalAlignment = VerticalAlignment.Center;
		wrapPanel3.Children.Add(border5);
		stackPanel6.Children.Add(wrapPanel3);
		TextBlock textBlock4 = KclUi.Label(KclProTools.IsCustomTheme ? (KclL.T("当前：自定义 ", "Current: custom ") + KclProTools.CustomThemeHex) : (KclL.T("当前主题：", "Current theme: ") + KclProTools.ThemePresetNames[Math.Max(0, Math.Min(KclProTools.ThemePresetNames.Length - 1, KclProTools.Theme))]), 10.5, bold: false, sub: true);
		textBlock4.Margin = new Thickness(0.0, 7.0, 0.0, 0.0);
		stackPanel6.Children.Add(textBlock4);
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel6, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		StackPanel stackPanel8 = new StackPanel();
		stackPanel8.Children.Add(KclUi.Label(KclL.T("性能与显示", "Performance & display"), 15.0, bold: true));
		stackPanel8.Children.Add(KclUi.Label(KclL.T("低配设备可开启性能模式：停止视频壁纸解码并降低界面动效负担。", "Performance mode stops video decoding and lowers UI motion cost."), 10.9, bold: false, sub: true));
		KclUi.AddGap(stackPanel8, 6.0);
		stackPanel8.Children.Add(KclUi.SettingRow(KclL.T("性能模式", "Performance mode"), KclL.T("关闭实时视频壁纸、降低玻璃刷新频率（仍保持液态玻璃观感）。", "Stops video wallpaper and reduces glass refresh."), KclUi.Toggle(KclStore.GetBool("PerformanceMode"), delegate(bool v)
		{
			KclStore.Set("PerformanceMode", v);
			WallpaperPro.ApplyPerformanceMode();
		})));
		stackPanel8.Children.Add(KclUi.SettingRow(KclL.T("跳过启动与关闭动画", "Skip launch/close animations"), KclL.T("启动器自身的入场动画会更快。", "Shortens launcher entrance animations."), KclUi.Toggle(KclStore.GetBool("SkipLaunchAnim"), delegate(bool v)
		{
			KclStore.Set("SkipLaunchAnim", v);
		})));
		stackPanel8.Children.Add(KclUi.SettingRow(KclL.T("减少动态效果", "Reduce motion"), KclL.T("关闭平滑滚动、按压弹簧与页面过渡。", "Disables smooth scroll, press springs and page transitions."), KclUi.Toggle(KclStore.GetBool("DisableAnimations"), delegate(bool v)
		{
			KclStore.Set("DisableAnimations", v);
		})));
		stackPanel8.Children.Add(KclUi.SettingRow(KclL.T("地图/投影预览强制 CPU 渲染", "Force CPU for map/schematic"), KclL.T("遇到显卡驱动问题时可开启，3D 预览使用软件渲染。", "Use software rendering for previews."), KclUi.Toggle(KclStore.GetBool("ForceCpuPreview"), delegate(bool v)
		{
			KclStore.Set("ForceCpuPreview", v);
			KclMotion.Toast(KclL.T("已保存，打开预览时生效", "Saved; applies when opening previews"));
		})));
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel8, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		return Page(stackPanel);
	}

	private static Border Margin(Border b, double left)
	{
		b.Margin = new Thickness(left, 0.0, 0.0, 0.0);
		return b;
	}

	public static UIElement BuildExperiments()
	{
		StackPanel stackPanel = KclUi.PageStack();
		stackPanel.Children.Add(KclUi.Header(KclL.T("实验功能", "Experiments"), KclL.T("渲染后端、启动流程加速与启动性能分析（设置写入本地配置）", "Render backend, startup acceleration and startup profiling")));
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(KclUi.Label(KclL.T("界面渲染模式", "UI render mode"), 14.5, bold: true));
		stackPanel2.Children.Add(KclUi.Label(KclL.T("自动：跟随 WPF 默认；优先 GPU：尽量使用硬件渲染；强制 CPU：显卡驱动异常时的兼容选项。", "Auto: WPF default; Prefer GPU: hardware; Force CPU: compatibility."), 10.8, bold: false, sub: true));
		KclUi.AddGap(stackPanel2, 8.0);
		string text = KclStore.GetString("ExpGpuMode", "auto");
		WrapPanel wrapPanel = new WrapPanel();
		string[][] array = new string[3][]
		{
			new string[2]
			{
				"auto",
				KclL.T("自动", "Auto")
			},
			new string[2]
			{
				"gpu",
				KclL.T("优先 GPU", "Prefer GPU")
			},
			new string[2]
			{
				"cpu",
				KclL.T("强制 CPU", "Force CPU")
			}
		};
		foreach (string[] mm in array)
		{
			string mid = mm[0];
			Border border = KclUi.Button(mm[1], delegate
			{
				KclStore.Set("ExpGpuMode", mid);
				ApplyGpuMode(mid);
				KclMotion.Toast(KclL.T("渲染模式已切换：", "Render mode: ") + mm[1]);
				KclHub.Open("experiments", withAnim: false, rebuild: true);
			}, primary: false, 12.0, small: true);
			if (text == mid)
			{
				border.Background = new SolidColorBrush(Color.FromArgb(204, 45, 122, 238));
			}
			border.Margin = new Thickness(0.0, 0.0, 8.0, 8.0);
			wrapPanel.Children.Add(border);
		}
		stackPanel2.Children.Add(wrapPanel);
		KclUi.AddGap(stackPanel2, 6.0);
		stackPanel2.Children.Add(KclUi.Divider());
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("启动流程加速", "Startup acceleration"), KclL.T("下次启动时跳过多余的主页重建与部分预加载取景，加快进入主界面。", "Skip extra home rebuilds and preheating on next launch."), KclUi.Toggle(KclStore.GetBool("ExpStartupAccel"), delegate(bool v)
		{
			KclStore.Set("ExpStartupAccel", v);
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("启动性能分析", "Startup profiling"), KclL.T("记录启动各阶段时间并显示最近一次启动的 KclGlass 日志摘要。", "Record startup phases and show summary."), KclUi.Toggle(KclStore.GetBool("ExpStartupProfile"), delegate(bool v)
		{
			KclStore.Set("ExpStartupProfile", v);
		})));
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel2, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(KclUi.Label(KclL.T("最近启动日志摘要", "Recent startup log"), 14.5, bold: true));
		TextBlock textBlock = new TextBlock
		{
			FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
			FontSize = 10.5,
			Foreground = KclUi.B(224, byte.MaxValue, byte.MaxValue, byte.MaxValue),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			MaxHeight = 240.0
		};
		try
		{
			string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL", "KclGlass.log");
			if (File.Exists(path))
			{
				string[] array2 = File.ReadAllLines(path);
				int count = Math.Max(0, array2.Length - 28);
				textBlock.Text = string.Join("\n", array2.Skip(count).ToArray());
			}
			else
			{
				textBlock.Text = KclL.T("暂无日志。", "No log yet.");
			}
		}
		catch (Exception ex)
		{
			textBlock.Text = ex.Message;
		}
		stackPanel3.Children.Add(new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Content = textBlock,
			MaxHeight = 240.0
		});
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		wrapPanel2.Children.Add(KclUi.Button(KclL.T("打开日志文件夹", "Open log folder"), delegate
		{
			KclUtil.OpenPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "PCL"));
		}, primary: false, 11.5, small: true));
		wrapPanel2.Children.Add(Margin(KclUi.Button(KclL.T("刷新摘要", "Refresh"), delegate
		{
			KclHub.Open("experiments", withAnim: false, rebuild: true);
		}, primary: false, 11.5, small: true), 8.0));
		stackPanel3.Children.Add(wrapPanel2);
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel3, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		return Page(stackPanel);
	}

	public static void ApplyGpuMode(string mode)
	{
		try
		{
			if (mode == "cpu")
			{
				RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
			}
			else if (mode == "gpu")
			{
				RenderOptions.ProcessRenderMode = RenderMode.Default;
			}
			else
			{
				RenderOptions.ProcessRenderMode = RenderMode.Default;
			}
		}
		catch
		{
		}
	}

	public static UIElement BuildSettings()
	{
		StackPanel stackPanel = KclUi.PageStack();
		stackPanel.Children.Add(KclUi.Header(KclL.T("下载与通用设置", "Download & General Settings"), KclL.T("下载线程、下载源、资源信息显示、自动中文与调试选项（直接写入 PCL 设置）", "Threads, sources, display, auto language and debug options")));
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(KclUi.Label(KclL.T("下载与资源", "Download & resources"), 15.0, bold: true));
		KclUi.AddGap(stackPanel2, 6.0);
		int thread = 63;
		try
		{
			thread = Settings.Get<int>("ToolDownloadThread", (McInstance)null);
		}
		catch
		{
		}
		Border border = KclUi.InputBox(thread.ToString(), "1 - 256", password: false, 110.0);
		TextBox tTb = FindTextBox(border);
		if (tTb != null)
		{
			tTb.LostKeyboardFocus += delegate
			{
				if (int.TryParse((tTb.Text ?? "").Trim(), out var result))
				{
					result = Math.Max(1, Math.Min(256, result));
					try
					{
						Settings.Set("ToolDownloadThread", (object)result, (McInstance)null);
					}
					catch
					{
					}
					tTb.Text = result.ToString();
					KclMotion.Toast(KclL.T("下载线程已保存：", "Download threads: ") + result);
				}
				else
				{
					tTb.Text = thread.ToString();
				}
			};
		}
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("最大下载线程数", "Max download threads"), KclL.T("默认 63；线程过高可能造成磁盘与界面卡顿。", "Default 63; too high may cause stutter."), border));
		stackPanel2.Children.Add(KclUi.Divider());
		int value = 1;
		int value2 = 1;
		int value3 = 2;
		int value4 = 0;
		int num = 1;
		try
		{
			value = Settings.Get<int>("ToolDownloadSource", (McInstance)null);
			value2 = Settings.Get<int>("ToolDownloadVersion", (McInstance)null);
			value3 = Settings.Get<int>("ToolDownloadMod", (McInstance)null);
			value4 = Settings.Get<int>("ToolModLocalNameStyle", (McInstance)null);
			num = Settings.Get<int>("ToolDownloadTranslateV2", (McInstance)null);
		}
		catch
		{
		}
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("下载源", "Download source"), KclL.T("切换 PCL 版本与基础资源下载源（0 官方 / 1 镜像）。", "0 official / 1 mirror."), NumberStepper(value, 0, 2, delegate(int v)
		{
			try
			{
				Settings.Set("ToolDownloadSource", (object)v, (McInstance)null);
			}
			catch
			{
			}
			KclMotion.Toast(KclL.T("下载源已设为 ", "Download source: ") + v);
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("版本列表源", "Version list source"), KclL.T("0 官方 / 1 镜像；影响版本列表加载速度。", "0 official / 1 mirror."), NumberStepper(value2, 0, 2, delegate(int v)
		{
			try
			{
				Settings.Set("ToolDownloadVersion", (object)v, (McInstance)null);
			}
			catch
			{
			}
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("社区资源来源", "Community resource source"), KclL.T("PCL 的 Mod / 整合包来源选项，保持与原生设置同步。", "Synced with PCL native setting."), NumberStepper(value3, 0, 2, delegate(int v)
		{
			try
			{
				Settings.Set("ToolDownloadMod", (object)v, (McInstance)null);
			}
			catch
			{
			}
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("资源文件名风格", "Local file name style"), KclL.T("0 保留原文件名；1 使用中文译名（由 PCL 处理）。", "0 original; 1 translated name."), NumberStepper(value4, 0, 1, delegate(int v)
		{
			try
			{
				Settings.Set("ToolModLocalNameStyle", (object)v, (McInstance)null);
			}
			catch
			{
			}
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("资源标题中文显示", "Localized resource titles"), KclL.T("下载列表优先显示中文译名。", "Prefer localized titles in lists."), KclUi.Toggle(num != 0, delegate(bool v)
		{
			try
			{
				Settings.Set("ToolDownloadTranslateV2", (object)(v ? 1 : 0), (McInstance)null);
			}
			catch
			{
			}
		})));
		stackPanel2.Children.Add(KclUi.Divider());
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("下载 Mod 前检查兼容性", "Check mod compatibility"), KclL.T("KCL 扩展：在下载确认前提示冲突与已启用 Mod 的关系。", "KCL: check conflicts before download."), KclUi.Toggle(KclStore.GetBool("DownloadCheckCompat", def: true), delegate(bool v)
		{
			KclStore.Set("DownloadCheckCompat", v);
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("下载 Mod 时检查前置", "Check prerequisites"), KclL.T("KCL 扩展：下载前解析必需前置并提供一键补全。", "KCL: resolve required prerequisites."), KclUi.Toggle(KclStore.GetBool("DownloadAutoDeps", def: true), delegate(bool v)
		{
			KclStore.Set("DownloadAutoDeps", v);
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("自动将游戏语言设为中文", "Auto Chinese language"), KclL.T("使用 KCL 快速启动/继续游玩前，将实例 options.txt 的 lang 改为 zh_cn。", "Sets options.txt lang to zh_cn before KCL launches."), KclUi.Toggle(KclStore.GetBool("GameLangAutoChinese", def: true), delegate(bool v)
		{
			KclStore.Set("GameLangAutoChinese", v);
		})));
		stackPanel2.Children.Add(KclUi.SettingRow(KclL.T("Mod 更新提醒横幅", "Mod update banner"), KclL.T("主页/启动时提示可用更新（KCL 扩展设置）。", "Show mod update reminders."), KclUi.Toggle(KclStore.GetBool("ModUpdateReminder", def: true), delegate(bool v)
		{
			KclStore.Set("ModUpdateReminder", v);
		})));
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel2, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		StackPanel updPanel = new StackPanel();
		updPanel.Children.Add(KclUi.Label(KclL.T("启动器更新与回滚", "Launcher Updates & Rollback"), 15.0, bold: true));
		KclUi.AddGap(updPanel, 6.0);
		updPanel.Children.Add(KclUi.SettingRow(KclL.T("测试版更新通道（Beta）", "Beta update channel"), KclL.T("开启后优先检查测试清单（预发布版本），关闭仅接收正式版更新；更新在关闭启动器后自动应用并保留配置。", "Prefer beta manifests; stable only when off. Updates apply on exit and keep settings."), KclUi.Toggle(KclAutoUpdate.IsBetaChannel, delegate(bool v)
		{
			KclStore.Set("UpdateBeta", v);
			KclMotion.Toast(v ? KclL.T("已切换到测试版更新通道", "Beta channel enabled") : KclL.T("已切换到稳定版更新通道", "Stable channel enabled"));
		})));
		string skippedVer = KclStore.GetString("SkippedUpdateVersion", "");
		if (!string.IsNullOrEmpty(skippedVer))
		{
			WrapPanel skipRow = new WrapPanel();
			TextBlock skipLbl = KclUi.Label(KclL.T("已跳过版本：V", "Skipped version: V") + skippedVer, 11.6, false, true);
			skipLbl.Margin = new Thickness(0, 0, 10, 0);
			skipLbl.VerticalAlignment = VerticalAlignment.Center;
			skipRow.Children.Add(skipLbl);
			skipRow.Children.Add(KclUi.Button(KclL.T("清除跳过", "Clear skip"), delegate
			{
				KclStore.Set("SkippedUpdateVersion", "");
				KclMotion.Toast(KclL.T("已恢复接收该版本更新提示", "Skipped version cleared"));
				KclHub.Open("settings", false, true);
			}, false, 11.4));
			updPanel.Children.Add(KclUi.SettingRow(KclL.T("跳过此版本", "Skipped version"), KclL.T("自动检查时不再提示该版本；手动点击「检查更新」仍可重新选择下载。", "Auto-check ignores this version; manual check still offers it."), skipRow));
		}
		updPanel.Children.Add(KclUi.Divider());
		WrapPanel updBtns = new WrapPanel();
		updBtns.Children.Add(KclUi.Button(KclL.T("立即检查更新", "Check for updates"), delegate { KclAutoUpdate.CheckNow(); }, true, 12.0));
		updBtns.Children.Add(Margin(KclUi.Button(KclL.T("回滚到上一备份", "Rollback to last backup"), delegate
		{
			string backup = KclAutoUpdate.LatestBackupDir();
			if (string.IsNullOrEmpty(backup))
			{
				KclMotion.Toast(KclL.T("暂无可回滚的更新备份（每次更新前会自动备份核心文件）", "No update backup available yet"), true);
				return;
			}
			string name = System.IO.Path.GetFileName(backup);
			if (KclHub.Confirm(KclL.T("回滚到上一版本？", "Rollback to previous version?"),
				KclL.T("将使用备份 " + name + " 恢复 KclGlass.dll 与启动器主程序；回滚程序会等你关闭启动器后自动应用并重新启动，账号、壁纸与 KCL 配置不受影响。", "Will restore KclGlass.dll and the launcher from backup " + name + " after you close the launcher and then restart automatically."),
				KclL.T("开始回滚", "Rollback"), KclL.T("取消", "Cancel")))
			{
				KclAutoUpdate.RequestRollback();
			}
		}, false, 12.0), 8.0));
		updPanel.Children.Add(KclUi.AddClickPadding(updBtns));
		TextBlock updHint = KclUi.Label(KclL.T("稳定版 / 测试版通道切换后，下次检查更新即生效；回滚会恢复更新前自动备份的核心文件。", "Channel changes apply on the next update check; rollback restores the auto-backed core files."), 10.8, false, true);
		updHint.Margin = new Thickness(0, 8, 0, 0);
		updPanel.Children.Add(updHint);
		stackPanel.Children.Add(KclUi.GlassCard(updPanel, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		KclUi.AddGap(stackPanel, 12.0);
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(KclUi.Label(KclL.T("通用与调试", "General & debug"), 15.0, bold: true));
		KclUi.AddGap(stackPanel3, 6.0);
		stackPanel3.Children.Add(KclUi.SettingRow(KclL.T("动画速度", "Animation speed"), KclL.T("10 标准 · 20 更快 · 29 关闭全部扩展动效。", "10 normal · 20 faster · 29 off."), SpeedStepper()));
		stackPanel3.Children.Add(KclUi.SettingRow(KclL.T("KCL 调试日志", "KCL debug log"), KclL.T("写入 PCL\\KclGlass.log 的详细日志，排查问题时开启。", "Verbose logs in PCL\\KclGlass.log."), KclUi.Toggle(KclStore.GetBool("DebugLog"), delegate(bool v)
		{
			KclStore.Set("DebugLog", v);
		})));
		stackPanel3.Children.Add(KclUi.SettingRow(KclL.T("下载时不复用已有文件", "Disable download file reuse"), KclL.T("对应 PCL 调试选项；开启后每次重新下载资源。", "Corresponds to PCL debug option."), KclUi.Toggle(KclStore.GetBool("DownloadNoReuse"), delegate(bool v)
		{
			KclStore.Set("DownloadNoReuse", v);
		})));
		stackPanel3.Children.Add(KclUi.SettingRow(KclL.T("下载随机延迟", "Random download delay"), KclL.T("对应 PCL 调试选项；用于规避部分站点限流。", "PCL debug option for rate limits."), KclUi.Toggle(KclStore.GetBool("DownloadRandomDelay"), delegate(bool v)
		{
			KclStore.Set("DownloadRandomDelay", v);
		})));
		stackPanel3.Children.Add(KclUi.Divider());
		WrapPanel wrapPanel = new WrapPanel();
		wrapPanel.Children.Add(KclUi.Button(KclL.T("导出 KCL 设置", "Export KCL settings"), ExportSettings, primary: true, 12.0));
		wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("导入 KCL 设置", "Import KCL settings"), ImportSettings, primary: false, 12.0), 8.0));
		wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("打开配置文件夹", "Open config folder"), delegate
		{
			KclStore.EnsureDir();
			KclUtil.OpenPath(KclStore.DataDir);
		}, primary: false, 12.0), 8.0));
		wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("清空 KCL 缓存", "Clear KCL cache"), ClearCache, primary: false, 12.0), 8.0));
		stackPanel3.Children.Add(KclUi.AddClickPadding(wrapPanel));
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel3, 20.0, new Thickness(18.0, 14.0, 18.0, 14.0)));
		return Page(stackPanel);
	}

	private static UIElement NumberStepper(int value, int min, int max, Action<int> onChange)
	{
		TextBlock lbl = KclUi.Label(value.ToString(), 12.5, bold: true);
		lbl.VerticalAlignment = VerticalAlignment.Center;
		lbl.Margin = new Thickness(8.0, 0.0, 8.0, 0.0);
		return new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)KclUi.Button("−", delegate
				{
					value = Math.Max(min, value - 1);
					lbl.Text = value.ToString();
					onChange(value);
				}, primary: false, 12.0, small: true),
				(UIElement)lbl,
				(UIElement)KclUi.Button("+", delegate
				{
					value = Math.Min(max, value + 1);
					lbl.Text = value.ToString();
					onChange(value);
				}, primary: false, 12.0, small: true)
			}
		};
	}

	private static UIElement SpeedStepper()
	{
		int v = KclStore.GetInt("AnimSpeed", 10);
		TextBlock lbl = KclUi.Label((v >= 29) ? KclL.T("关闭", "Off") : v.ToString(), 12.5, bold: true);
		lbl.VerticalAlignment = VerticalAlignment.Center;
		lbl.Margin = new Thickness(8.0, 0.0, 8.0, 0.0);
		int[] steps = new int[5] { 6, 10, 16, 22, 29 };
		return new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Children = 
			{
				(UIElement)KclUi.Button("−", delegate
				{
					int num = Array.FindIndex(steps, (int x) => x >= v);
					if (num < 0)
					{
						num = steps.Length - 1;
					}
					num = Math.Max(0, num - 1);
					v = steps[num];
					KclStore.Set("AnimSpeed", v);
					lbl.Text = ((v >= 29) ? KclL.T("关闭", "Off") : v.ToString());
				}, primary: false, 12.0, small: true),
				(UIElement)lbl,
				(UIElement)KclUi.Button("+", delegate
				{
					int num = Array.FindIndex(steps, (int x) => x > v);
					if (num < 0)
					{
						num = steps.Length - 1;
					}
					v = steps[num];
					KclStore.Set("AnimSpeed", v);
					lbl.Text = ((v >= 29) ? KclL.T("关闭", "Off") : v.ToString());
				}, primary: false, 12.0, small: true)
			}
		};
	}

	private static void ExportSettings()
	{
		try
		{
			SaveFileDialog saveFileDialog = new SaveFileDialog
			{
				Filter = "KCL Config (*.json)|*.json",
				FileName = "KCLPro_settings.json"
			};
			if (saveFileDialog.ShowDialog() == true)
			{
				Dictionary<string, object> dictionary = new Dictionary<string, object>();
				dictionary["path"] = Path.Combine(KclStore.DataDir, "config.json");
				dictionary["config"] = KclStore.ReadJson(Path.Combine(KclStore.DataDir, "config.json"), new Dictionary<string, object>());
				Dictionary<string, object> dictionary2 = new Dictionary<string, object>();
				try
				{
					dictionary2["ToolDownloadThread"] = Settings.Get<int>("ToolDownloadThread", (McInstance)null);
					dictionary2["ToolDownloadSource"] = Settings.Get<int>("ToolDownloadSource", (McInstance)null);
					dictionary2["ToolDownloadVersion"] = Settings.Get<int>("ToolDownloadVersion", (McInstance)null);
					dictionary2["ToolDownloadMod"] = Settings.Get<int>("ToolDownloadMod", (McInstance)null);
					dictionary2["ToolModLocalNameStyle"] = Settings.Get<int>("ToolModLocalNameStyle", (McInstance)null);
					dictionary2["ToolDownloadTranslateV2"] = Settings.Get<int>("ToolDownloadTranslateV2", (McInstance)null);
					dictionary2["UiMusicVolume"] = Settings.Get<int>("UiMusicVolume", (McInstance)null);
					dictionary2["UiMusicRandom"] = Settings.Get<bool>("UiMusicRandom", (McInstance)null);
				}
				catch
				{
				}
				dictionary["pcl"] = dictionary2;
				KclStore.WriteJson(saveFileDialog.FileName, dictionary);
				KclMotion.Toast(KclL.T("设置已导出", "Settings exported"));
			}
		}
		catch (Exception ex)
		{
			KclMotion.Toast(KclL.T("导出失败：", "Export failed: ") + KclUtil.CleanError(ex), error: true);
		}
	}

	private static void ImportSettings()
	{
		try
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Filter = "KCL Config (*.json)|*.json|All files|*.*"
			};
			if (openFileDialog.ShowDialog() != true)
			{
				return;
			}
			Dictionary<string, object> dictionary = KclStore.ReadJson<Dictionary<string, object>>(openFileDialog.FileName, null);
			if (dictionary == null)
			{
				KclMotion.Toast(KclL.T("文件无效", "Invalid file"), error: true);
				return;
			}
			if (dictionary.TryGetValue("config", out var value))
			{
				Dictionary<string, object> dictionary2 = KclStore.Serializer.ConvertToType<Dictionary<string, object>>(value);
				if (dictionary2 != null)
				{
					KclStore.WriteJson(Path.Combine(KclStore.DataDir, "config.json"), dictionary2);
					KclMotion.Toast(KclL.T("设置已导入，重启启动器后全部生效", "Settings imported; restart to apply all"));
				}
			}
			if (dictionary.TryGetValue("pcl", out var value2))
			{
				Dictionary<string, object> dictionary3 = KclStore.Serializer.ConvertToType<Dictionary<string, object>>(value2);
				if (dictionary3 != null)
				{
					foreach (KeyValuePair<string, object> item in dictionary3)
					{
						try
						{
							string key = item.Key;
							object value3 = item.Value;
							typeof(ModMain).Assembly.GetType("PCL.Settings.Setting");
							if (value3 is int)
							{
								Settings.Set(key, (object)Convert.ToInt32(value3), (McInstance)null);
							}
							else if (value3 is bool)
							{
								Settings.Set(key, (object)Convert.ToBoolean(value3), (McInstance)null);
							}
							else if (value3 is string)
							{
								Settings.Set(key, (object)Convert.ToString(value3), (McInstance)null);
							}
						}
						catch
						{
						}
					}
				}
			}
			KclHub.Open("settings", withAnim: false, rebuild: true);
		}
		catch (Exception ex)
		{
			KclMotion.Toast(KclL.T("导入失败：", "Import failed: ") + KclUtil.CleanError(ex), error: true);
		}
	}

	private static void ClearCache()
	{
		try
		{
			long num = 0L;
			string path = Path.Combine(KclStore.DataDir, "cache");
			if (Directory.Exists(path))
			{
				foreach (string item in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
				{
					try
					{
						num += new FileInfo(item).Length;
						File.Delete(item);
					}
					catch
					{
					}
				}
			}
			string[] files = Directory.GetFiles(Path.Combine(KclStore.BaseDir, "PCL"), "KclGlass.log.*");
			foreach (string fileName in files)
			{
				try
				{
					new FileInfo(fileName).Delete();
				}
				catch
				{
				}
			}
			KclMotion.Toast(KclL.T("缓存已清理，释放 ", "Cache cleared, freed ") + KclUtil.FmtBytes(num));
		}
		catch (Exception ex)
		{
			KclMotion.Toast(KclUtil.CleanError(ex), error: true);
		}
	}

	public static UIElement BuildOnboarding()
	{
		StackPanel stackPanel = KclUi.PageStack();
		stackPanel.Children.Add(KclUi.Header(KclL.T("新手引导", "Welcome Guide"), KclL.T("5 步认识 KCL PRO 工作台 · 可随时跳过或重新打开", "5 quick steps · skip or replay anytime")));
		int num = 5;
		if (_onboardStep < 0)
		{
			_onboardStep = 0;
		}
		if (_onboardStep >= num)
		{
			_onboardStep = num - 1;
		}
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Margin = new Thickness(0.0, 2.0, 0.0, 10.0)
		};
		for (int i = 0; i < num; i++)
		{
			stackPanel2.Children.Add(new Border
			{
				Width = ((i == _onboardStep) ? 26 : 9),
				Height = 9.0,
				CornerRadius = new CornerRadius(5.0),
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
				Background = ((i <= _onboardStep) ? new SolidColorBrush(KclUi.Accent) : new SolidColorBrush(Color.FromArgb(64, byte.MaxValue, byte.MaxValue, byte.MaxValue)))
			});
		}
		stackPanel.Children.Add(stackPanel2);
		StackPanel stackPanel3 = new StackPanel();
		string text = "";
		string text2 = "";
		switch (_onboardStep)
		{
		case 0:
			text = KclL.T("认识 KCL PRO", "Welcome to KCL PRO");
			text2 = KclL.T("KCL PRO 在 PCL 2.13 之上加入透明液态玻璃界面、3D 皮肤框与 KCL 工作台。\n\n左侧导航栏用于切换 PCL 原生页面；主页的「KCL 功能入口」按钮可以一键打开所有扩展功能。", "KCL PRO adds a liquid-glass shell, 3D skin frame and this Workbench on top of PCL.\n\nThe sidebar switches native PCL pages; the KCL Tools buttons on home open every extension.");
			break;
		case 1:
			text = KclL.T("登录你的账号", "Sign in to your account");
			text2 = KclL.T("支持 Microsoft 正版、离线账号与 Yggdrasil 外置登录（如 LittleSkin）。\n\n打开「账号中心」可添加/切换账号，并给每个账号设置自定义卡片背景；在「皮肤与披风」可以把本地皮肤套给离线角色。", "Supports Microsoft, offline and Yggdrasil accounts (e.g. LittleSkin).\n\nUse Accounts to add/switch accounts and set card backgrounds; use Skins & Capes to apply local skins to offline profiles.");
			break;
		case 2:
			text = KclL.T("安装游戏版本", "Install a game version");
			text2 = KclL.T("如果还没有游戏版本，可以在 PCL 原生「下载」页安装原版、Forge/Fabric 或整合包。\n\n安装完成后回到「版本管理」即可搜索与切换；启动前建议在「启动与内存」确认内存分配。", "Install vanilla, Forge/Fabric or modpacks from PCL's Download page.\n\nThen manage and switch versions in Instances; set memory in Launch & Memory.");
			break;
		case 3:
			text = KclL.T("界面导览", "Interface tour");
			text2 = KclL.T("工作台侧边栏：开始、AI 工坊、账号中心、皮肤与披风、版本管理、启动与内存、Java 管理、存档地图、世界与存档、种子探索、投影预览、壁纸与外观、联机大厅、实验功能、下载与设置、新手引导。\n主页左侧 3D 圆框上方有上次存档的「继续游玩」快捷入口；主页右侧保持 PCL 原生界面。\n账号区原本的换皮肤 / 修改信息 / 切换账号三个按钮收在 3D 圆框底部。\n联机大厅：内置陶瓦开房 / 加入与组件管理。\n壁纸与外观：图片 / 视频 / 跟随系统壁纸，性能与显示选项。", "Workbench sidebar: Start, AI Studio, Accounts, Skins & Capes, Instances, Launch & RAM, Java, World Map, Worlds, Seeds, Schematics, Wallpaper, Multiplayer, Experiments, Settings, Guide.\nAbove the 3D frame on the left is the Continue Playing shortcut for the last world; the right side stays native PCL.\nThe original skin / profile / switch-account buttons live at the bottom of the 3D frame.\nMultiplayer: built-in Terracotta rooms and component manager.\nWallpaper: image / video / system wallpaper, performance & display options.");
			break;
		case 4:
			text = KclL.T("你准备好了", "You're all set");
			text2 = KclL.T("所有扩展功能都使用实时液态玻璃，可以在左侧随时切换页面。\n\n你可以在「下载与设置」调整动效速度、下载源与语言；以后想重看引导，可再次点击「新手引导」。", "Every extension uses real-time liquid glass. Switch pages from the left at any time.\n\nAdjust motion speed, download source and language in Settings; replay this guide anytime.");
			break;
		}
		stackPanel3.Children.Add(KclUi.Label(text, 22.0, bold: true));
		KclUi.AddGap(stackPanel3, 8.0);
		stackPanel3.Children.Add(KclUi.Label(text2, 12.5, bold: false, sub: true));
		if (_onboardStep == 1)
		{
			KclUi.AddGap(stackPanel3, 12.0);
			WrapPanel wrapPanel = new WrapPanel();
			wrapPanel.Children.Add(KclUi.Button(KclL.T("打开账号中心", "Open Accounts"), delegate
			{
				KclHub.Open("accounts");
			}, primary: true, 12.0));
			wrapPanel.Children.Add(Margin(KclUi.Button(KclL.T("打开皮肤与披风", "Open Skins"), delegate
			{
				KclHub.Open("skins");
			}, primary: false, 12.0), 8.0));
			stackPanel3.Children.Add(wrapPanel);
		}
		else if (_onboardStep == 2)
		{
			KclUi.AddGap(stackPanel3, 12.0);
			WrapPanel wrapPanel2 = new WrapPanel();
			wrapPanel2.Children.Add(KclUi.Button(KclL.T("打开 PCL 下载页", "Open PCL Download"), delegate
			{
				try
				{
					KclHub.Close();
					if (ModMain.FrmMain != null)
					{
						ModMain.FrmMain.PageChange(FormMain.PageType.Download);
					}
				}
				catch
				{
				}
			}, primary: true, 12.0));
			wrapPanel2.Children.Add(Margin(KclUi.Button(KclL.T("打开版本管理", "Open Instances"), delegate
			{
				KclHub.Open("instances");
			}, primary: false, 12.0), 8.0));
			stackPanel3.Children.Add(wrapPanel2);
		}
		stackPanel.Children.Add(KclUi.GlassCard(stackPanel3, 22.0, new Thickness(22.0, 18.0, 22.0, 18.0)));
		KclUi.AddGap(stackPanel, 12.0);
		WrapPanel wrapPanel3 = new WrapPanel();
		Border border = KclUi.Button(KclL.T("上一步", "Previous"), delegate
		{
			_onboardStep = Math.Max(0, _onboardStep - 1);
			KclHub.Open("onboarding", withAnim: false, rebuild: true);
		}, primary: false, 12.0);
		border.IsEnabled = _onboardStep > 0;
		border.Opacity = ((_onboardStep > 0) ? 1.0 : 0.35);
		wrapPanel3.Children.Add(border);
		wrapPanel3.Children.Add(Margin(KclUi.Button(KclL.T("跳过引导", "Skip"), delegate
		{
			KclStore.Set("OnboardingDone", true);
			KclMotion.Toast(KclL.T("已跳过引导，可随时在侧栏重新打开", "Skipped; replay from the sidebar anytime"));
			KclHub.Open("overview", withAnim: false, rebuild: true);
		}, primary: false, 12.0), 8.0));
		if (_onboardStep < num - 1)
		{
			wrapPanel3.Children.Add(Margin(KclUi.Button(KclL.T("下一步", "Next"), delegate
			{
				_onboardStep++;
				KclHub.Open("onboarding", withAnim: false, rebuild: true);
			}, primary: true, 12.0), 8.0));
		}
		else
		{
			wrapPanel3.Children.Add(Margin(KclUi.Button(KclL.T("完成，进入工作台", "Finish"), delegate
			{
				KclStore.Set("OnboardingDone", true);
				_onboardStep = 0;
				KclMotion.Toast(KclL.T("欢迎使用 KCL PRO 工作台", "Welcome to KCL PRO"));
				KclHub.Open("overview", withAnim: false, rebuild: true);
			}, primary: true, 12.0), 8.0));
		}
		stackPanel.Children.Add(wrapPanel3);
		return Page(stackPanel);
	}
}
