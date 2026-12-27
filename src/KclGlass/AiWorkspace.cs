using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PCL;

namespace KclGlass
{
    /// <summary>AI 工坊：多模型接入 + 本地加密 Key + 工具调用循环 + 对话控制台。</summary>
    internal static class AiWorkspace
    {
        private sealed class Preset
        {
            public string Id, Name, Protocol, DefaultBase, DefaultModel;
            public Preset(string id, string name, string protocol, string b, string m) { Id = id; Name = name; Protocol = protocol; DefaultBase = b; DefaultModel = m; }
        }

        private static readonly Preset[] Presets =
        {
            new Preset("qwen", "通义千问", "openai", "https://dashscope.aliyuncs.com/compatible-mode/v1", "qwen-plus"),
            new Preset("zhipu", "智谱 GLM", "openai", "https://open.bigmodel.cn/api/paas/v4", "glm-4-plus"),
            new Preset("moonshot", "月之暗面 Kimi", "openai", "https://api.moonshot.cn/v1", "moonshot-v1-8k"),
            new Preset("doubao", "豆包 · 方舟", "openai", "https://ark.cn-beijing.volces.com/api/v3", "doubao-1-5-pro-32k-250115"),
            new Preset("siliconflow", "硅基流动", "openai", "https://api.siliconflow.cn/v1", "deepseek-ai/DeepSeek-V3"),
            new Preset("custom", "自定义 OpenAI 兼容", "openai", "http://127.0.0.1:8000/v1", ""),
            new Preset("anthropic", "Anthropic / Claude", "anthropic", "https://api.anthropic.com/v1", "claude-sonnet-4-5"),
            new Preset("ollama", "Ollama 本地", "ollama", "http://127.0.0.1:11434", "qwen2.5:7b"),
            new Preset("lmstudio", "LM Studio", "openai", "http://127.0.0.1:1234/v1", "")
        };

        private static readonly string[] AllToolGroups = { "instances", "mods", "logs", "settings", "account", "system", "files", "websearch", "webfetch", "modrinth", "world", "restore", "skills", "guide" };
        private static readonly Dictionary<string, string> ToolGroupMap = BuildToolGroupMap();

        private sealed class AiConfig
        {
            public string ProviderId, Name, Protocol, BaseUrl, Model, ApiKey, Reasoning, SystemPrompt;
            public bool HasKey;
        }

        private sealed class Turn
        {
            public string Role; // user / assistant / error
            public string Content;
        }

        private sealed class HttpResult
        {
            public int Status;
            public string Body;
            public string Error;
        }

        private static readonly List<Turn> History = new List<Turn>();
        private static bool _sending;
        private static string _uiProvider;
        private static string _uiReasoning = "default";
        private static HashSet<string> _uiTools = new HashSet<string>(AllToolGroups);
        private static Border _baseBox, _modelBox, _keyBox, _systemBox, _chatInputHost, _sendBtn, _fetchBtn;
        private static TextBox _chatInputTb;
        private static TextBlock _modelsLbl, _statusLbl;
        private static StackPanel _chatStack;
        private static ScrollViewer _chatScroll;
        private static string PendingPrompt = "";

        /// <summary>由其它页面调用：填入排障问题并打开 AI 工坊。</summary>
        public static void Prompt(string text)
        {
            PendingPrompt = text ?? "";
            try { KclHub.Open("ai"); } catch { }
        }

        // ------------------------------------------------------------------ 页面构建

        public static UIElement Build()
        {
            _chatStack = null; _chatScroll = null; _chatInputTb = null; _sendBtn = null; _fetchBtn = null;
            _modelsLbl = null; _statusLbl = null;

            var sp = KclUi.PageStack();
            sp.Children.Add(KclUi.Header(
                KclL.T("AI 工坊", "AI Studio"),
                KclL.T("多模型接入 · 工具调用 · 本地加密保存 API Key · 内置排错指南", "Multi-provider · tool calling · DPAPI-encrypted keys · built-in troubleshooting")));

            string activeId = KclStore.GetString("AiProvider", "qwen");
            if (Presets.All(p => p.Id != activeId)) activeId = "qwen";
            _uiProvider = activeId;
            var preset = PresetById(activeId);
            _uiReasoning = KclStore.GetString("AiReasoning", "default");
            if (_uiReasoning != "low" && _uiReasoning != "medium" && _uiReasoning != "high") _uiReasoning = "default";
            string toolsCsv = KclStore.GetString("AiTools", string.Join(",", AllToolGroups));
            _uiTools = new HashSet<string>(toolsCsv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0));

            // ---------------- 模型接入卡片
            var cfg = new StackPanel();
            cfg.Children.Add(KclUi.Label(KclL.T("模型接入", "Model provider"), 15, true));
            cfg.Children.Add(KclUi.Label(KclL.T("先选服务商，再填 API Key 与模型名；Key 用 Windows DPAPI（当前用户）加密保存到 PCL\\KCLPro\\config.json。", "Pick a provider, enter API key and model. Keys are encrypted with Windows DPAPI for the current user."), 10.8, false, true));
            KclUi.AddGap(cfg, 9);

            var chips = new WrapPanel();
            foreach (var p in Presets)
            {
                string pid = p.Id;
                var chip = KclUi.Button(p.Name, () =>
                {
                    try { SaveConfigFromUi(false); } catch { }
                    KclStore.Set("AiProvider", pid);
                    KclHub.Open("ai", false, true);
                }, pid == activeId, 11.4, true);
                chip.Margin = new Thickness(0, 0, 7, 7);
                chips.Children.Add(chip);
            }
            cfg.Children.Add(chips);
            KclUi.AddGap(cfg, 4);

            string baseUrl = KclStore.GetString("AiCfg_" + activeId + "_Base", preset.DefaultBase);
            string modelName = KclStore.GetString("AiCfg_" + activeId + "_Model", preset.DefaultModel);
            string keyPlain = KclSecret.Unprotect(KclStore.GetString("AiCfg_" + activeId + "_Key", ""));
            string systemPrompt = KclStore.GetString("AiSystem", "");
            string modelsCsv = KclStore.GetString("AiCfg_" + activeId + "_Models", "");
            string[] modelList = modelsCsv.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);

            cfg.Children.Add(KclUi.Label(KclL.T("接口地址（Base URL）", "Base URL"), 11, false, true));
            _baseBox = KclUi.InputBox(baseUrl, "https://...", false, double.NaN, 34);
            cfg.Children.Add(_baseBox);
            KclUi.AddGap(cfg, 7);

            cfg.Children.Add(KclUi.Label(KclL.T("模型名称", "Model"), 11, false, true));
            _modelBox = KclUi.InputBox(modelName, KclL.T("例如 qwen-plus / deepseek-ai/DeepSeek-V3", "e.g. qwen-plus"), false, double.NaN, 34);
            cfg.Children.Add(_modelBox);
            KclUi.AddGap(cfg, 7);

            cfg.Children.Add(KclUi.Label(KclL.T("API Key", "API Key"), 11, false, true));
            _keyBox = KclUi.InputBox(keyPlain, KclL.T("sk-...（本地服务可留空）", "sk-... (optional for local endpoints)"), false, double.NaN, 34);
            cfg.Children.Add(_keyBox);
            KclUi.AddGap(cfg, 7);

            // 推理强度
            var reasonRow = new WrapPanel();
            string[] rIds = { "default", "low", "medium", "high" };
            string[] rZh = { "默认", "低", "中", "高" };
            string[] rEn = { "Default", "Low", "Medium", "High" };
            for (int i = 0; i < rIds.Length; i++)
            {
                string rid = rIds[i];
                var rb = KclUi.Button(KclL.T(rZh[i], rEn[i]), () =>
                {
                    _uiReasoning = rid;
                    try { SaveConfigFromUi(false); } catch { }
                    KclStore.Set("AiReasoning", rid);
                    KclHub.Open("ai", false, true);
                }, rid == _uiReasoning, 11.2, true);
                rb.Margin = new Thickness(0, 0, 6, 0);
                reasonRow.Children.Add(rb);
            }
            cfg.Children.Add(KclUi.SettingRow(KclL.T("推理强度", "Reasoning effort"), KclL.T("对支持推理参数的 OpenAI 兼容端点 / Anthropic / Ollama 生效，不支持时自动回退。", "Applied when supported; falls back automatically."), reasonRow, true));
            cfg.Children.Add(KclUi.Divider());

            // 系统提示词
            cfg.Children.Add(KclUi.Label(KclL.T("自定义系统提示词（可选）", "Custom system prompt (optional)"), 11, false, true));
            TextBox sysTb;
            _systemBox = MultilineBox(systemPrompt, 64, out sysTb);
            cfg.Children.Add(_systemBox);
            KclUi.AddGap(cfg, 8);

            var actions = new WrapPanel();
            actions.Children.Add(KclUi.Button(KclL.T("保存配置", "Save"), () => SaveConfigFromUi(true), true, 12));
            _fetchBtn = KclUi.Button(KclL.T("拉取模型 / 测试连接", "Fetch models / test"), async () => { await FetchModelsAsync(); }, false, 12);
            _fetchBtn.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(_fetchBtn);
            actions.Children.Add(Margin(KclUi.Button(KclL.T("打开数据目录", "Open data folder"), () => KclUtil.OpenPath(KclStore.DataDir), false, 12), 8));
            cfg.Children.Add(actions);
            KclUi.AddGap(cfg, 5);

            _modelsLbl = KclUi.Label(
                modelList.Length > 0
                    ? KclL.T("已缓存模型（" + modelList.Length + "）：", "Cached models (" + modelList.Length + "): ") + string.Join("、", modelList.Take(6)) + (modelList.Length > 6 ? " …" : "")
                    : KclL.T("尚未拉取模型列表，点「拉取模型 / 测试连接」验证 Key 并缓存模型名。", "No cached models yet. Click Fetch models to verify the key."),
                10.7, false, true);
            cfg.Children.Add(_modelsLbl);

            sp.Children.Add(KclUi.GlassCard(cfg, 20, new Thickness(18, 15, 18, 14)));
            KclUi.AddGap(sp, 11);

            // ---------------- 工具权限卡片
            var toolsPanel = new StackPanel();
            toolsPanel.Children.Add(KclUi.Label(KclL.T("工具权限", "Tool permissions"), 15, true));
            toolsPanel.Children.Add(KclUi.Label(KclL.T("按分组开关；关闭后模型无法读取或修改对应范围。所有改动类工具仅限 KCL PRO 配置、AI 工作区和还原点。", "Toggle tool groups. Write tools are limited to KCL PRO config, AI workspace and restore points."), 10.8, false, true));
            KclUi.AddGap(toolsPanel, 6);
            var toolGrid = new Grid();
            toolGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            toolGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int rr = 0; rr < 6; rr++) toolGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AddToolToggle(toolGrid, 0, 0, "instances", KclL.T("实例与 Mod 检查", "Instances & mods"), KclL.T("列出版本、检查 Mod 重复与已知冲突", "List instances, duplicate/conflict mods"));
            AddToolToggle(toolGrid, 0, 2, "logs", KclL.T("崩溃日志分析", "Crash logs"), KclL.T("读取最新 crash-report / latest.log 尾部", "Read crash report / latest.log tail"));
            AddToolToggle(toolGrid, 1, 0, "settings", KclL.T("设置查询与非敏感修改", "Settings read/write"), KclL.T("可读写内存、UI、下载等白名单设置键", "Whitelisted settings keys only"));
            AddToolToggle(toolGrid, 1, 2, "account", KclL.T("账号与皮肤信息", "Account & skin"), KclL.T("仅读取当前账号类型/离线名/皮肤模式，不读凭据", "Reads non-secret profile summary"));
            AddToolToggle(toolGrid, 2, 0, "system", KclL.T("系统 / 进程 / 剪贴板", "System / processes / clipboard"), KclL.T("系统信息、内存、进程列表与剪贴板读写", "System info, memory, processes, clipboard"));
            AddToolToggle(toolGrid, 2, 2, "files", KclL.T("AI 工作区文件", "AI workspace files"), KclL.T("仅在 PCL\\KCLPro\\ai_workspace 内读写", "Sandboxed inside ai_workspace"));
            AddToolToggle(toolGrid, 3, 0, "web", KclL.T("网页搜索与读取", "Web search & fetch"), KclL.T("联网搜索并抓取公开网页正文", "Search and fetch public web pages"));
            AddToolToggle(toolGrid, 3, 2, "modrinth", KclL.T("资源搜索（Modrinth）", "Modrinth search"), KclL.T("按关键词搜索 Mod / 整合包 / 资源包", "Search mods, modpacks, resource packs"));
            AddToolToggle(toolGrid, 4, 0, "world", KclL.T("世界列表与种子预测", "Worlds & seed prediction"), KclL.T("列出存档、用种子探索器估算群系与结构", "List saves; simulate biomes & structures"));
            AddToolToggle(toolGrid, 4, 2, "restore", KclL.T("还原点管理", "Restore points"), KclL.T("备份 / 列出 / 恢复 KCL PRO 配置", "Backup, list and restore KCL PRO config"));
            AddToolToggle(toolGrid, 5, 0, "skills", KclL.T("自定义 SKILL.md", "Custom SKILL.md"), KclL.T("只读读取 PCL\\KCLPro\\skills 下的 Markdown 指南", "Read-only Markdown guides in skills folder"));
            AddToolToggle(toolGrid, 5, 2, "guide", KclL.T("内置排错指南", "Built-in troubleshooting"), KclL.T("崩溃诊断、Mod/光影冲突与性能调优手册", "Crash, conflict and performance handbook"));
            toolsPanel.Children.Add(toolGrid);
            sp.Children.Add(KclUi.GlassCard(toolsPanel, 20, new Thickness(18, 14, 18, 14)));
            KclUi.AddGap(sp, 11);

            // ---------------- 对话控制台
            var chatPanel = new StackPanel();
            chatPanel.Children.Add(KclUi.Label(KclL.T("对话控制台", "Chat console"), 15, true));
            chatPanel.Children.Add(KclUi.Label(KclL.T("可让它检查 Mod 冲突、分析崩溃日志、预测种子结构、搜索 Modrinth 等；每轮最多自动调用 6 次工具。", "Ask it to check mod conflicts, analyze crashes, predict seeds, search Modrinth, etc. Up to 6 tool rounds per message."), 10.8, false, true));
            KclUi.AddGap(chatPanel, 8);

            _chatStack = new StackPanel { Margin = new Thickness(4, 2, 8, 2) };
            _chatScroll = new ScrollViewer
            {
                Height = 320,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
                Content = _chatStack
            };
            var chatInner = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(Color.FromArgb(0x26, 0x06, 0x10, 0x22)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4, 6, 2, 6),
                Child = _chatScroll
            };
            chatPanel.Children.Add(chatInner);
            KclUi.AddGap(chatPanel, 9);
            RenderHistory();

            _chatInputHost = MultilineBox("", 60, out _chatInputTb);
            if (_chatInputTb != null)
            {
                _chatInputTb.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
                    {
                        e.Handled = true;
                        DoSend();
                    }
                };
            }
            chatPanel.Children.Add(_chatInputHost);
            KclUi.AddGap(chatPanel, 8);

            var sendRow = new Grid();
            sendRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sendRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _statusLbl = KclUi.Label(KclL.T("就绪 · Enter 发送，Shift+Enter 换行", "Ready · Enter sends, Shift+Enter newline"), 10.7, false, true);
            _statusLbl.VerticalAlignment = VerticalAlignment.Center;
            sendRow.Children.Add(_statusLbl);
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
            btnRow.Children.Add(KclUi.Button(KclL.T("清空对话", "Clear"), () =>
            {
                History.Clear();
                if (_chatStack != null) RenderHistory();
                SetStatus(KclL.T("已清空对话", "Conversation cleared"));
            }, false, 11.5, true));
            _sendBtn = KclUi.Button(KclL.T("发送", "Send"), DoSend, true, 12);
            _sendBtn.Margin = new Thickness(8, 0, 0, 0);
            _sendBtn.MinWidth = 74;
            btnRow.Children.Add(_sendBtn);
            Grid.SetColumn(btnRow, 1);
            sendRow.Children.Add(btnRow);
            chatPanel.Children.Add(sendRow);

            sp.Children.Add(KclUi.GlassCard(chatPanel, 20, new Thickness(18, 15, 18, 14)));
            if (!string.IsNullOrEmpty(PendingPrompt) && _chatInputTb != null)
            {
                try
                {
                    _chatInputTb.Text = PendingPrompt;
                    _chatInputTb.CaretIndex = _chatInputTb.Text.Length;
                    SetStatus(KclL.T("已自动填入崩溃日志排障问题 · 点击「发送」即可开始分析", "Crash prompt filled · click Send to analyze"));
                }
                catch { }
                PendingPrompt = "";
            }
            return KclUi.Scroll(sp);
        }

        private static Border Margin(Border b, double left) { b.Margin = new Thickness(left, 0, 0, 0); return b; }

        private static void AddToolToggle(Grid grid, int row, int col, string groupId, string title, string desc)
        {
            string gid = groupId == "web" ? "websearch" : groupId;
            bool state = _uiTools.Contains(gid) || (groupId == "web" && _uiTools.Contains("webfetch"));
            var rowPanel = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            rowPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            left.Children.Add(KclUi.Label(title, 12.2, true));
            var d = KclUi.Label(desc, 10.3, false, true);
            d.Margin = new Thickness(0, 1, 0, 0);
            left.Children.Add(d);
            rowPanel.Children.Add(left);
            var tg = KclUi.Toggle(state, v =>
            {
                if (groupId == "web")
                {
                    if (v) { _uiTools.Add("websearch"); _uiTools.Add("webfetch"); }
                    else { _uiTools.Remove("websearch"); _uiTools.Remove("webfetch"); }
                }
                else
                {
                    if (v) _uiTools.Add(gid); else _uiTools.Remove(gid);
                }
                SaveToolsCsv();
            });
            Grid.SetColumn(tg, 1);
            rowPanel.Children.Add(tg);
            if (row > 0) rowPanel.Margin = new Thickness(0, 4, 0, 4);
            Grid.SetRow(rowPanel, row);
            Grid.SetColumn(rowPanel, col);
            grid.Children.Add(rowPanel);
        }

        private static Border MultilineBox(string text, double height, out TextBox tb)
        {
            tb = new TextBox
            {
                Text = text ?? "",
                FontFamily = KclUi.Font,
                FontSize = 12.5,
                Foreground = Brushes.White,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CaretBrush = Brushes.White,
                SelectionBrush = new SolidColorBrush(Color.FromArgb(0x99, 0x5A, 0xA8, 0xFF)),
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Padding = new Thickness(10, 7, 8, 7),
                MinHeight = height,
                MaxHeight = height,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            var host = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = tb
            };
            tb.GotKeyboardFocus += (s, e) => { host.BorderBrush = KclUi.BC(0xD8, KclUi.Accent); host.Background = new SolidColorBrush(Color.FromArgb(0x3A, 0x20, 0x38, 0x60)); };
            tb.LostKeyboardFocus += (s, e) => { host.BorderBrush = new SolidColorBrush(Color.FromArgb(0x5A, 0xFF, 0xFF, 0xFF)); host.Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)); };
            return host;
        }

        private static Preset PresetById(string id)
        {
            var p = Presets.FirstOrDefault(x => x.Id == id);
            return p ?? Presets[0];
        }

        private static TextBox FindText(DependencyObject root)
        {
            if (root == null) return null;
            var tb = root as TextBox;
            if (tb != null) return tb;
            int n = 0; try { n = VisualTreeHelper.GetChildrenCount(root); } catch { }
            for (int i = 0; i < n; i++)
            {
                var r = FindText(VisualTreeHelper.GetChild(root, i));
                if (r != null) return r;
            }
            return null;
        }

        private static string BoxText(Border box)
        {
            try { var tb = FindText(box); return tb != null ? (tb.Text ?? "") : ""; } catch { return ""; }
        }

        private static void SaveToolsCsv()
        {
            KclStore.Set("AiTools", string.Join(",", AllToolGroups.Where(g => _uiTools.Contains(g))));
        }

        private static void SaveConfigFromUi(bool toast)
        {
            string id = _uiProvider ?? "qwen";
            if (_baseBox != null) KclStore.Set("AiCfg_" + id + "_Base", BoxText(_baseBox).Trim());
            if (_modelBox != null) KclStore.Set("AiCfg_" + id + "_Model", BoxText(_modelBox).Trim());
            if (_keyBox != null)
            {
                string plain = BoxText(_keyBox).Trim();
                KclStore.Set("AiCfg_" + id + "_Key", KclSecret.Protect(plain));
            }
            if (_systemBox != null) KclStore.Set("AiSystem", BoxText(_systemBox).Trim());
            KclStore.Set("AiReasoning", _uiReasoning ?? "default");
            SaveToolsCsv();
            if (toast) KclHub.ShowToast(KclL.T("AI 配置已保存", "AI settings saved"));
        }

        private static AiConfig LoadConfig()
        {
            string id = KclStore.GetString("AiProvider", "qwen");
            var p = PresetById(id);
            string keyEnc = KclStore.GetString("AiCfg_" + id + "_Key", "");
            string key = KclSecret.Unprotect(keyEnc);
            return new AiConfig
            {
                ProviderId = id,
                Name = p.Name,
                Protocol = p.Protocol,
                BaseUrl = KclStore.GetString("AiCfg_" + id + "_Base", p.DefaultBase).Trim(),
                Model = KclStore.GetString("AiCfg_" + id + "_Model", p.DefaultModel).Trim(),
                ApiKey = key,
                HasKey = !string.IsNullOrEmpty(key),
                Reasoning = KclStore.GetString("AiReasoning", "default"),
                SystemPrompt = KclStore.GetString("AiSystem", "")
            };
        }

        // ------------------------------------------------------------------ 对话 UI

        private static void RenderHistory()
        {
            if (_chatStack == null) return;
            _chatStack.Children.Clear();
            if (History.Count == 0)
            {
                _chatStack.Children.Add(MakeBubble(KclL.T("你好，我是 KCL PRO 的 AI 工坊助手。先在上方配置模型，然后可以问我：帮我查启动失败的崩溃日志 / 检查这个整合包的 Mod 冲突 / 给 123456789 估算下界堡垒位置 / 在 Modrinth 搜一个 1.21 的钠替代光影？", "Hi! Configure a model above, then ask me to inspect crash logs, mod conflicts, predict seed structures or search Modrinth."), false, true, true));
                return;
            }
            foreach (var t in History) _chatStack.Children.Add(MakeBubble(t.Content, t.Role == "user", t.Role == "error", false));
            ScheduleScrollToEnd();
        }

        private static Border MakeBubble(string text, bool user, bool error, bool intro)
        {
            var lbl = KclUi.Label(text ?? "", 12.1, false, false, true);
            if (user) lbl.FontWeight = FontWeights.SemiBold;
            var b = new Border
            {
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(12, 8, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
                MaxWidth = 690,
                HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Background = user
                    ? new SolidColorBrush(Color.FromArgb(0xB8, 0x2D, 0x7A, 0xEE))
                    : error
                        ? new SolidColorBrush(Color.FromArgb(0x60, 0xA8, 0x29, 0x3A))
                        : new SolidColorBrush(Color.FromArgb(0x2A, 0xFF, 0xFF, 0xFF)),
                BorderBrush = user
                    ? new SolidColorBrush(Color.FromArgb(0x88, 0xA8, 0xDA, 0xFF))
                    : error
                        ? new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0x9D, 0xA8))
                        : new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(1),
                Child = lbl
            };
            if (error) lbl.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0xDC, 0xE0));
            if (intro) lbl.Foreground = KclUi.B(0xDC, 0xFF, 0xFF, 0xFF);
            return b;
        }

        private static void AddTurn(string role, string content)
        {
            History.Add(new Turn { Role = role, Content = content ?? "" });
            // 只保留最近 24 条，避免上下文无限增长
            while (History.Count > 24)
            {
                int idx = History.FindIndex(t => t.Role != "error");
                if (idx < 0) { History.Clear(); break; }
                History.RemoveAt(idx);
            }
            if (_chatStack != null)
            {
                if (History.Count == 1) _chatStack.Children.Clear();
                _chatStack.Children.Add(MakeBubble(content, role == "user", role == "error", false));
                ScheduleScrollToEnd();
            }
        }

        private static void ScheduleScrollToEnd()
        {
            if (_chatScroll == null) return;
            try { _chatScroll.Dispatcher.BeginInvoke(new Action(() => { try { _chatScroll.ScrollToEnd(); } catch { } }), DispatcherPriority.Background); } catch { }
        }

        private static void SetStatus(string text)
        {
            try { if (_statusLbl != null) _statusLbl.Text = text ?? ""; } catch { }
        }

        private static void SetBusy(bool busy)
        {
            _sending = busy;
            try
            {
                if (_sendBtn != null) { _sendBtn.IsEnabled = !busy; _sendBtn.Opacity = busy ? 0.5 : 1.0; }
                if (_fetchBtn != null) { _fetchBtn.IsEnabled = !busy; _fetchBtn.Opacity = busy ? 0.5 : 1.0; }
            }
            catch { }
        }

        private static async void DoSend()
        {
            if (_sending) return;
            string text = _chatInputTb != null ? (_chatInputTb.Text ?? "").Trim() : "";
            if (text.Length == 0) { SetStatus(KclL.T("请输入内容", "Type something first")); return; }
            try { SaveConfigFromUi(false); } catch { }
            if (_chatInputTb != null) _chatInputTb.Text = "";
            AddTurn("user", text);

            var cfg = LoadConfig();
            if (string.IsNullOrWhiteSpace(cfg.BaseUrl)) { AddTurn("error", KclL.T("请先填写接口地址。", "Base URL is empty.")); SetStatus(KclL.T("缺少接口地址", "Missing Base URL")); return; }
            if (string.IsNullOrWhiteSpace(cfg.Model)) { AddTurn("error", KclL.T("请先填写模型名称（可点「拉取模型」获取列表）。", "Model name is empty — fetch models or type one.")); SetStatus(KclL.T("缺少模型名称", "Missing model")); return; }

            SetBusy(true);
            SetStatus(KclL.T("正在思考…", "Thinking…"));
            string reply;
            try
            {
                reply = await SendWithToolsAsync(cfg);
            }
            catch (Exception ex)
            {
                string msg = KclUtil.CleanError(ex);
                AddTurn("error", KclL.T("请求失败：", "Request failed: ") + msg);
                SetStatus(KclL.T("发送失败", "Failed"));
                SetBusy(false);
                return;
            }
            if (string.IsNullOrWhiteSpace(reply)) reply = KclL.T("（模型没有返回内容）", "(empty reply)");
            AddTurn("assistant", reply.Trim());
            SetStatus(KclL.T("完成 · Enter 发送，Shift+Enter 换行", "Done · Enter sends, Shift+Enter newline"));
            SetBusy(false);
        }

        private static List<Turn> SnapshotHistory()
        {
            var list = new List<Turn>();
            foreach (var t in History)
            {
                if (t.Role == "user" || t.Role == "assistant") list.Add(t);
            }
            // 只带最近 16 条给模型
            if (list.Count > 16) list = list.Skip(list.Count - 16).ToList();
            return list;
        }

        private static string BuildSystemPrompt(AiConfig cfg)
        {
            var sb = new StringBuilder();
            sb.AppendLine("你是内置于 KCL PRO（Minecraft 启动器）的 AI 工坊助手，使用简洁、可执行的中文回答，必要时用步骤列表。");
            sb.AppendLine("重要规则：");
            sb.AppendLine("1. 涉及用户本机状态（版本、Mod、崩溃日志、内存、Java、设置、存档、种子、进程、剪贴板）时，先调用工具读取真实数据，不要凭空猜测。");
            sb.AppendLine("2. 修改设置、文件或还原配置前，先说明将改什么；修改后调用工具确认结果。绝不尝试读取或输出账号凭据、Token、API Key。");
            sb.AppendLine("3. 工具失败时说明失败原因并给出替代方案；不要编造搜索结果或文件内容。");
            sb.AppendLine("4. 种子/地形工具是模拟预览，必须提醒用户不等同于游戏真实生成。");
            sb.AppendLine();
            sb.AppendLine("内置排错指南（也可调用 get_guide 获取完整版）：");
            sb.AppendLine("· 崩溃诊断：先 read_crash_logs；重点看 'Exception in thread main'、'Caused by'、'Mixin apply failed'、'NoClassDefFoundError'、'GL error'、'OutOfMemoryError'、缺失依赖 Mod。");
            sb.AppendLine("· Mod/光影冲突：check_mods 查重复与 OptiFine+Sodium / Iris+OptiFine / OptiFabric+Sodium / Rubidium/Embeddium+Sodium 等；提示用户保留一种渲染方案并匹配 MC 版本与加载器。");
            sb.AppendLine("· 性能调优：检查 java 位数与版本（MC 1.17+ 需 Java 17/21，1.16- 用 Java 8）、内存分配（8GB 物理内存建议 2-4G，16G 建议 4-6G，不要给满）、JVM 参数、渲染距离、光影与实体渲染。");
            sb.AppendLine("· 启动失败：优先检查日志尾部最后 40 行，常见原因为 Java 路径失效、Mod 放错目录、版本依赖缺失、整合包不完整。");
            sb.AppendLine("· 还原点：修改关键配置前可先 create_restore_point 备份 KCL PRO 配置，设置写坏时用 restore_restore_point 恢复。");
            if (!string.IsNullOrWhiteSpace(cfg.SystemPrompt))
            {
                sb.AppendLine();
                sb.AppendLine("用户自定义系统提示词：");
                sb.AppendLine(cfg.SystemPrompt);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ 拉取模型

        private static async Task FetchModelsAsync()
        {
            if (_sending) return;
            try { SaveConfigFromUi(false); } catch { }
            var cfg = LoadConfig();
            if (string.IsNullOrWhiteSpace(cfg.BaseUrl)) { KclHub.ShowToast(KclL.T("请先填写接口地址", "Base URL is empty"), true); return; }
            SetBusy(true);
            SetStatus(KclL.T("正在连接并拉取模型列表…", "Fetching models…"));
            try
            {
                var names = new List<string>();
                if (cfg.Protocol == "ollama")
                {
                    var res = await HttpAsync("GET", JoinUrl(cfg.BaseUrl, "api/tags"), null, null);
                    if (res.Status < 200 || res.Status >= 300) throw new Exception(DescribeHttpError(res));
                    var d = ParseDict(res.Body);
                    foreach (var m in AsArr(Get(d, "models")))
                    {
                        string n = Str(AsDict(m), "name");
                        if (string.IsNullOrEmpty(n)) n = Str(AsDict(m), "model");
                        if (!string.IsNullOrEmpty(n)) names.Add(n);
                    }
                }
                else if (cfg.Protocol == "anthropic")
                {
                    var h = new Dictionary<string, string>();
                    if (cfg.HasKey) h["x-api-key"] = cfg.ApiKey;
                    h["anthropic-version"] = "2023-06-01";
                    var res = await HttpAsync("GET", StripTrailingSlash(cfg.BaseUrl) + "/models", null, h);
                    if (res.Status < 200 || res.Status >= 300) throw new Exception(DescribeHttpError(res));
                    var d = ParseDict(res.Body);
                    foreach (var m in AsArr(Get(d, "data")))
                    {
                        string id = Str(AsDict(m), "id");
                        if (!string.IsNullOrEmpty(id)) names.Add(id);
                    }
                }
                else
                {
                    var headers = new Dictionary<string, string>();
                    if (cfg.HasKey) headers["Authorization"] = "Bearer " + cfg.ApiKey;
                    var res = await HttpAsync("GET", StripTrailingSlash(cfg.BaseUrl) + "/models", null, headers);
                    if (res.Status < 200 || res.Status >= 300) throw new Exception(DescribeHttpError(res));
                    object root = KclStore.Serializer.DeserializeObject(res.Body);
                    var arr = root is object[] ? (object[])root : AsArr(Get(ParseDict(res.Body), "data"));
                    foreach (var m in arr)
                    {
                        var md = AsDict(m);
                        string id = Str(md, "id");
                        if (string.IsNullOrEmpty(id)) id = Str(md, "name");
                        if (!string.IsNullOrEmpty(id)) names.Add(id);
                    }
                }
                names = names.Distinct().OrderBy(x => x).ToList();
                if (names.Count == 0)
                {
                    SetStatus(KclL.T("连接成功，但服务端没有返回模型列表", "Connected, but no models were returned"));
                    KclHub.ShowToast(KclL.T("连接成功，但模型列表为空", "Connected, but model list is empty"));
                    return;
                }
                KclStore.Set("AiCfg_" + cfg.ProviderId + "_Models", string.Join("\n", names.ToArray()));
                if (_modelsLbl != null) _modelsLbl.Text = KclL.T("已缓存模型（" + names.Count + "）：", "Cached models (" + names.Count + "): ") + string.Join("、", names.Take(6)) + (names.Count > 6 ? " …" : "");
                // 当前模型为空时自动填入第一个
                if (_modelBox != null)
                {
                    var tb = FindText(_modelBox);
                    if (tb != null && string.IsNullOrWhiteSpace(tb.Text))
                    {
                        tb.Text = names[0];
                        KclStore.Set("AiCfg_" + cfg.ProviderId + "_Model", names[0]);
                    }
                }
                SetStatus(KclL.T("模型列表已更新（" + names.Count + " 个）", "Models updated (" + names.Count + ")"));
                KclHub.ShowToast(KclL.T("连接成功，已获取 " + names.Count + " 个模型", "Connected: " + names.Count + " models"));
            }
            catch (Exception ex)
            {
                string msg = KclUtil.CleanError(ex);
                SetStatus(KclL.T("拉取失败：", "Fetch failed: ") + msg);
                KclHub.ShowToast(KclL.T("拉取失败：", "Fetch failed: ") + msg, true);
            }
            finally { SetBusy(false); }
        }

        // ------------------------------------------------------------------ 工具调用主循环

        private static async Task<string> SendWithToolsAsync(AiConfig cfg)
        {
            if (cfg.Protocol == "ollama") return await SendOllamaAsync(cfg);
            if (cfg.Protocol == "anthropic") return await SendAnthropicAsync(cfg);
            return await SendOpenAiAsync(cfg);
        }

        private static string ChatUrl(string baseUrl, string suffix)
        {
            string b = StripTrailingSlash(baseUrl);
            if (b.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return b;
            if (suffix == "/chat/completions" && b.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return b;
            return b + suffix;
        }

        private static string StripTrailingSlash(string s)
        {
            return (s ?? "").Trim().TrimEnd('/');
        }

        private static string JoinUrl(string baseUrl, string path)
        {
            string b = StripTrailingSlash(baseUrl);
            if (b.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)) b = b.Substring(0, b.Length - 3);
            return b + "/" + path.TrimStart('/');
        }

        private static List<object> BuildOpenAiToolDefs()
        {
            var list = new List<object>();
            foreach (var td in AllToolDefs())
            {
                string name = Str(AsDict(td), "name");
                if (!IsToolEnabled(name)) continue;
                var fn = new Dictionary<string, object>
                {
                    {"name", name},
                    {"description", Str(AsDict(td), "desc")},
                    {"parameters", AsDict(td)["parameters"]}
                };
                list.Add(new Dictionary<string, object> { { "type", "function" }, { "function", fn } });
            }
            return list;
        }

        private static async Task<string> SendOpenAiAsync(AiConfig cfg)
        {
            var url = ChatUrl(cfg.BaseUrl, "/chat/completions");
            var headers = new Dictionary<string, string>();
            if (cfg.HasKey) headers["Authorization"] = "Bearer " + cfg.ApiKey;
            headers["Accept"] = "application/json";

            var msgs = new List<object>();
            msgs.Add(new Dictionary<string, object> { { "role", "system" }, { "content", BuildSystemPrompt(cfg) } });
            foreach (var t in SnapshotHistory())
                msgs.Add(new Dictionary<string, object> { { "role", t.Role }, { "content", t.Content } });

            string reasoningEffort = cfg.Reasoning == "low" ? "low" : cfg.Reasoning == "medium" ? "medium" : cfg.Reasoning == "high" ? "high" : null;
            for (int round = 0; round < 6; round++)
            {
                var openAiTools = BuildOpenAiToolDefs();
                var body = new Dictionary<string, object>
                {
                    { "model", cfg.Model },
                    { "messages", msgs },
                    { "temperature", 0.6 }
                };
                if (openAiTools.Count > 0)
                {
                    body["tools"] = openAiTools;
                    body["tool_choice"] = "auto";
                }
                bool withReasoning = !string.IsNullOrEmpty(reasoningEffort);
                if (withReasoning) body["reasoning_effort"] = reasoningEffort;

                var res = await HttpAsync("POST", url, KclStore.Serializer.Serialize(body), headers);
                if (withReasoning && res.Status == 400 && IsReasoningRejection(res.Body))
                {
                    body.Remove("reasoning_effort");
                    res = await HttpAsync("POST", url, KclStore.Serializer.Serialize(body), headers);
                }
                if (res.Status < 200 || res.Status >= 300) throw new Exception(DescribeHttpError(res));

                var root = ParseDict(res.Body);
                var choices = AsArr(Get(root, "choices"));
                if (choices.Length == 0) throw new Exception(KclL.T("模型响应缺少 choices", "Response missing choices"));
                var choice = AsDict(choices[0]);
                var message = AsDict(Get(choice, "message"));
                string content = Str(message, "content");
                object tcObj = Get(message, "tool_calls");
                var toolCalls = AsArr(tcObj);
                if (toolCalls.Length == 0)
                {
                    if (string.IsNullOrWhiteSpace(content))
                    {
                        string refusal = Str(message, "refusal");
                        return string.IsNullOrWhiteSpace(refusal) ? "" : refusal;
                    }
                    return content;
                }

                // 回填 assistant 的 tool_calls
                var normalizedCalls = new List<object>();
                foreach (var tc in toolCalls)
                {
                    var tcd = AsDict(tc);
                    string id = Str(tcd, "id");
                    if (string.IsNullOrEmpty(id)) id = "call_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                    var fn = AsDict(Get(tcd, "function"));
                    normalizedCalls.Add(new Dictionary<string, object>
                    {
                        { "id", id },
                        { "type", "function" },
                        { "function", new Dictionary<string, object> { { "name", Str(fn, "name") }, { "arguments", ArgToJson(Get(fn, "arguments")) } } }
                    });
                }
                msgs.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", content ?? "" }, { "tool_calls", normalizedCalls } });

                foreach (var caseObj in normalizedCalls)
                {
                    var cd = AsDict(caseObj);
                    var fn = AsDict(Get(cd, "function"));
                    string name = Str(fn, "name");
                    string args = Str(fn, "arguments");
                    SetStatus(KclL.T("正在调用工具：" + name, "Running tool: " + name));
                    string result = await ExecuteToolAsync(name, args);
                    if (result.Length > 14000) result = result.Substring(0, 14000) + "\n…(已截断)";
                    msgs.Add(new Dictionary<string, object>
                    {
                        { "role", "tool" }, { "tool_call_id", Str(cd, "id") }, { "name", name }, { "content", result }
                    });
                }
            }
            return KclL.T("已达到单轮最多 6 次工具调用上限，请缩小问题范围后重试。", "Reached the 6 tool-call round limit; please narrow the request.");
        }

        private static async Task<string> SendOllamaAsync(AiConfig cfg)
        {
            var url = JoinUrl(cfg.BaseUrl, "api/chat");
            var msgs = new List<object>();
            msgs.Add(new Dictionary<string, object> { { "role", "system" }, { "content", BuildSystemPrompt(cfg) } });
            foreach (var t in SnapshotHistory())
                msgs.Add(new Dictionary<string, object> { { "role", t.Role }, { "content", t.Content } });

            for (int round = 0; round < 6; round++)
            {
                var ollamaTools = BuildOpenAiToolDefs();
                var body = new Dictionary<string, object>
                {
                    { "model", cfg.Model },
                    { "messages", msgs },
                    { "stream", false }
                };
                if (ollamaTools.Count > 0) body["tools"] = ollamaTools;
                bool withThink = cfg.Reasoning == "low" || cfg.Reasoning == "medium" || cfg.Reasoning == "high";
                if (withThink) body["think"] = true;

                var res = await HttpAsync("POST", url, KclStore.Serializer.Serialize(body), null);
                if (withThink && res.Status == 400)
                {
                    body.Remove("think");
                    res = await HttpAsync("POST", url, KclStore.Serializer.Serialize(body), null);
                }
                if (res.Status < 200 || res.Status >= 300) throw new Exception(DescribeHttpError(res));
                var root = ParseDict(res.Body);
                var message = AsDict(Get(root, "message"));
                string content = Str(message, "content");
                var toolCalls = AsArr(Get(message, "tool_calls"));
                if (toolCalls.Length == 0) return content;

                var normalized = new List<object>();
                foreach (var tc in toolCalls)
                {
                    var tcd = AsDict(tc);
                    var fn = AsDict(Get(tcd, "function"));
                    normalized.Add(new Dictionary<string, object>
                    {
                        { "function", new Dictionary<string, object> { { "name", Str(fn, "name") }, { "arguments", ArgToDict(Get(fn, "arguments")) } } }
                    });
                }
                msgs.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", content ?? "" }, { "tool_calls", normalized } });

                foreach (var caseObj in normalized)
                {
                    var fn = AsDict(Get(AsDict(caseObj), "function"));
                    string name = Str(fn, "name");
                    string argsJson = KclStore.Serializer.Serialize(Get(fn, "arguments"));
                    SetStatus(KclL.T("正在调用工具：" + name, "Running tool: " + name));
                    string result = await ExecuteToolAsync(name, argsJson);
                    if (result.Length > 14000) result = result.Substring(0, 14000) + "\n…(已截断)";
                    msgs.Add(new Dictionary<string, object> { { "role", "tool" }, { "tool_name", name }, { "content", result } });
                }
            }
            return KclL.T("已达到单轮最多 6 次工具调用上限。", "Reached the 6 tool-call round limit.");
        }

        private static List<object> BuildAnthropicToolDefs()
        {
            var list = new List<object>();
            foreach (var td in AllToolDefs())
            {
                string name = Str(AsDict(td), "name");
                if (!IsToolEnabled(name)) continue;
                list.Add(new Dictionary<string, object>
                {
                    { "name", name },
                    { "description", Str(AsDict(td), "desc") },
                    { "input_schema", AsDict(td)["parameters"] }
                });
            }
            return list;
        }

        private static async Task<string> SendAnthropicAsync(AiConfig cfg)
        {
            var url = ChatUrl(cfg.BaseUrl, "/messages");
            var headers = new Dictionary<string, string>();
            if (cfg.HasKey) headers["x-api-key"] = cfg.ApiKey;
            headers["anthropic-version"] = "2023-06-01";

            var msgs = new List<object>();
            foreach (var t in SnapshotHistory())
                msgs.Add(new Dictionary<string, object> { { "role", t.Role }, { "content", t.Content } });

            int budget = cfg.Reasoning == "low" ? 1024 : cfg.Reasoning == "medium" ? 2048 : cfg.Reasoning == "high" ? 4096 : 0;
            for (int round = 0; round < 6; round++)
            {
                var anthTools = BuildAnthropicToolDefs();
                var body = new Dictionary<string, object>
                {
                    { "model", cfg.Model },
                    { "max_tokens", Math.Max(2048, budget + 1536) },
                    { "system", BuildSystemPrompt(cfg) },
                    { "messages", msgs }
                };
                if (anthTools.Count > 0) body["tools"] = anthTools;
                if (budget > 0) body["thinking"] = new Dictionary<string, object> { { "type", "enabled" }, { "budget_tokens", budget } };

                var res = await HttpAsync("POST", url, KclStore.Serializer.Serialize(body), headers);
                if (budget > 0 && res.Status == 400)
                {
                    body.Remove("thinking");
                    res = await HttpAsync("POST", url, KclStore.Serializer.Serialize(body), headers);
                }
                if (res.Status < 200 || res.Status >= 300) throw new Exception(DescribeHttpError(res));
                var root = ParseDict(res.Body);
                var contentBlocks = AsArr(Get(root, "content"));
                var text = new StringBuilder();
                var toolUses = new List<KeyValuePair<string, string>>(); // id -> name
                var toolInputs = new Dictionary<string, object>();
                foreach (var b in contentBlocks)
                {
                    var bd = AsDict(b);
                    string type = Str(bd, "type");
                    if (type == "text") text.Append(Str(bd, "text"));
                    else if (type == "tool_use")
                    {
                        string id = Str(bd, "id");
                        string name = Str(bd, "name");
                        toolUses.Add(new KeyValuePair<string, string>(id, name));
                        toolInputs[id] = Get(bd, "input");
                    }
                }
                if (toolUses.Count == 0) return text.ToString();

                msgs.Add(new Dictionary<string, object> { { "role", "assistant" }, { "content", contentBlocks } });
                var resultBlocks = new List<object>();
                foreach (var tu in toolUses)
                {
                    string name = tu.Value;
                    string argsJson = KclStore.Serializer.Serialize(toolInputs[tu.Key]);
                    SetStatus(KclL.T("正在调用工具：" + name, "Running tool: " + name));
                    string result = await ExecuteToolAsync(name, argsJson);
                    if (result.Length > 14000) result = result.Substring(0, 14000) + "\n…(已截断)";
                    resultBlocks.Add(new Dictionary<string, object>
                    {
                        { "type", "tool_result" }, { "tool_use_id", tu.Key }, { "content", result }
                    });
                }
                msgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", resultBlocks } });
            }
            return KclL.T("已达到单轮最多 6 次工具调用上限。", "Reached the 6 tool-call round limit.");
        }

        private static bool IsReasoningRejection(string body)
        {
            string s = (body ?? "").ToLowerInvariant();
            return s.Contains("reasoning_effort") || s.Contains("reasoning") || s.Contains("unknown field") || s.Contains("extra_forbidden") || s.Contains("unrecognized");
        }

        private static string ArgToJson(object o)
        {
            if (o == null) return "{}";
            var s = o as string;
            if (s != null) return string.IsNullOrWhiteSpace(s) ? "{}" : s;
            try { return KclStore.Serializer.Serialize(o); } catch { return "{}"; }
        }

        private static object ArgToDict(object o)
        {
            if (o == null) return new Dictionary<string, object>();
            if (o is Dictionary<string, object>) return o;
            var s = o as string;
            if (s != null)
            {
                try { var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(s); return d ?? new Dictionary<string, object>(); } catch { return new Dictionary<string, object>(); }
            }
            return o;
        }

        // ------------------------------------------------------------------ HTTP / JSON 基础

        private static async Task<HttpResult> HttpAsync(string method, string url, string body, Dictionary<string, string> headers)
        {
            return await Task.Run(() =>
            {
                try
                {
                    try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
                    using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(90) })
                    {
                        using (var req = new HttpRequestMessage(new HttpMethod(method), url))
                        {
                            req.Headers.TryAddWithoutValidation("User-Agent", "KCL-PRO-AI/1.3");
                            if (headers != null)
                            {
                                foreach (var kv in headers)
                                {
                                    if (string.IsNullOrEmpty(kv.Key)) continue;
                                    if (!req.Headers.TryAddWithoutValidation(kv.Key, kv.Value))
                                    {
                                        try { req.Headers.TryAddWithoutValidation(kv.Key, kv.Value); } catch { }
                                    }
                                }
                            }
                            if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                            using (var resp = client.SendAsync(req).GetAwaiter().GetResult())
                            {
                                string txt = resp.Content != null ? resp.Content.ReadAsStringAsync().GetAwaiter().GetResult() : "";
                                return new HttpResult { Status = (int)resp.StatusCode, Body = txt ?? "" };
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Exception e = ex;
                    while (e is AggregateException && e.InnerException != null) e = e.InnerException;
                    return new HttpResult { Status = -1, Error = e.Message ?? e.GetType().Name };
                }
            });
        }

        private static string DescribeHttpError(HttpResult res)
        {
            if (res == null) return "无响应";
            if (res.Status < 0) return res.Error ?? "网络错误";
            string body = res.Body ?? "";
            string hint = "";
            if (res.Status == 401 || res.Status == 403) hint = "（API Key 无效或无权限）";
            else if (res.Status == 404) hint = "（接口地址或模型名不存在）";
            else if (res.Status == 429) hint = "（请求过于频繁或额度不足）";
            else if (res.Status == 400) hint = "（请求参数被拒绝）";
            if (body.Length > 420) body = body.Substring(0, 420) + "…";
            return "HTTP " + res.Status + hint + "：" + body.Trim();
        }

        private static Dictionary<string, object> ParseDict(string json)
        {
            try
            {
                var d = KclStore.Serializer.Deserialize<Dictionary<string, object>>(json ?? "");
                return d ?? new Dictionary<string, object>();
            }
            catch { return new Dictionary<string, object>(); }
        }

        private static Dictionary<string, object> AsDict(object o)
        {
            var d = o as Dictionary<string, object>;
            if (d != null) return d;
            var di = o as IDictionary;
            if (di != null)
            {
                var r = new Dictionary<string, object>();
                foreach (DictionaryEntry e in di) r[Convert.ToString(e.Key)] = e.Value;
                return r;
            }
            return new Dictionary<string, object>();
        }

        private static object[] AsArr(object o)
        {
            if (o == null) return new object[0];
            var a = o as object[];
            if (a != null) return a;
            var l = o as ArrayList;
            if (l != null) return l.ToArray();
            var ie = o as IEnumerable;
            if (ie != null && !(o is string))
            {
                var list = new List<object>();
                foreach (var x in ie) list.Add(x);
                return list.ToArray();
            }
            return new object[0];
        }

        private static object Get(Dictionary<string, object> d, string key)
        {
            if (d == null || key == null) return null;
            object v;
            return d.TryGetValue(key, out v) ? v : null;
        }

        private static string Str(Dictionary<string, object> d, string key)
        {
            object v = Get(d, key);
            if (v == null) return "";
            if (v is string) return (string)v;
            try { return Convert.ToString(v); } catch { return ""; }
        }

        // ------------------------------------------------------------------ 工具定义与派发

        private static Dictionary<string, string> BuildToolGroupMap()
        {
            var m = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Action<string, string> add = (n, g) => m[n] = g;
            add("list_instances", "instances");
            add("check_mods", "instances");
            add("read_crash_logs", "logs");
            add("get_setting", "settings");
            add("set_setting", "settings");
            add("get_account_info", "account");
            add("system_info", "system");
            add("list_processes", "system");
            add("clipboard_read", "system");
            add("clipboard_write", "system");
            add("fs_list", "files");
            add("fs_read", "files");
            add("fs_write", "files");
            add("web_search", "websearch");
            add("web_fetch", "webfetch");
            add("search_modrinth", "modrinth");
            add("list_worlds", "world");
            add("predict_seed", "world");
            add("create_restore_point", "restore");
            add("list_restore_points", "restore");
            add("restore_restore_point", "restore");
            add("list_skills", "skills");
            add("read_skill", "skills");
            add("get_guide", "guide");
            return m;
        }

        private static bool IsToolEnabled(string name)
        {
            string g;
            if (!ToolGroupMap.TryGetValue(name, out g)) return false;
            return _uiTools.Contains(g) || _uiTools.Count == 0 && false;
        }

        private static Dictionary<string, object> Prop(string type, string desc)
        {
            return new Dictionary<string, object> { { "type", type }, { "description", desc } };
        }

        private static Dictionary<string, object> Td(string name, string desc, string group, Dictionary<string, object> props, params string[] required)
        {
            var parameters = new Dictionary<string, object> { { "type", "object" } };
            if (props != null && props.Count > 0) parameters["properties"] = props;
            if (required != null && required.Length > 0) parameters["required"] = required;
            var inner = new Dictionary<string, object>
            {
                { "name", name }, { "desc", desc }, { "group", group }, { "parameters", parameters }
            };
            return inner;
        }

        private static List<Dictionary<string, object>> AllToolDefs()
        {
            var l = new List<Dictionary<string, object>>();
            l.Add(Td("list_instances", "列出所有 Minecraft 实例（名称、版本、目录、Mod 数量、是否当前选中）。", "instances", null));
            l.Add(Td("check_mods", "检查指定实例（默认当前实例）的 Mod 目录：数量、禁用项、重复 Mod、已知冲突组合。", "instances",
                new Dictionary<string, object> { { "instance", Prop("string", "实例名称（可选）") } }));
            l.Add(Td("read_crash_logs", "读取最新崩溃报告或 latest.log 尾部用于诊断。", "logs",
                new Dictionary<string, object> { { "instance", Prop("string", "实例名称（可选）") }, { "lines", Prop("integer", "读取行数 20-200，默认 80") } }));

            l.Add(Td("get_setting", "读取 PCL 设置键的值（账号/凭据类键会被拒绝）。", "settings",
                new Dictionary<string, object> { { "key", Prop("string", "设置键名，如 LaunchArgumentRam") }, { "instance", Prop("string", "实例名称（可选，读取实例级设置）") } }, "key"));
            l.Add(Td("set_setting", "修改白名单内的 PCL 设置键（内存、UI、下载、启动标题/服务器等），自动按类型转换。", "settings",
                new Dictionary<string, object> { { "key", Prop("string", "设置键名") }, { "value", Prop("string", "新值（字符串，自动转 bool/int/double）") }, { "instance", Prop("string", "实例名称（可选，写实例级设置）") } }, "key", "value"));

            l.Add(Td("get_account_info", "读取当前账号类型、离线名/正版昵称与皮肤模式摘要（不读取任何 Token）。", "account", null));

            l.Add(Td("system_info", "读取系统版本、CPU 核心数、内存占用、Java 配置数量和启动器目录磁盘信息。", "system", null));
            l.Add(Td("list_processes", "列出占用内存最高的进程（前 12 个）。", "system", null));
            l.Add(Td("clipboard_read", "读取系统剪贴板文本（最长 2000 字符）。", "system", null));
            l.Add(Td("clipboard_write", "写入系统剪贴板。", "system",
                new Dictionary<string, object> { { "text", Prop("string", "要写入的文本") } }, "text"));

            l.Add(Td("fs_list", "列出 AI 工作区（PCL\\KCLPro\\ai_workspace）内的文件。", "files",
                new Dictionary<string, object> { { "path", Prop("string", "工作区内相对路径，默认根目录") } }));
            l.Add(Td("fs_read", "读取 AI 工作区内的文本文件。", "files",
                new Dictionary<string, object> { { "path", Prop("string", "相对路径") }, { "max_chars", Prop("integer", "最多读取字符数，默认 6000") } }, "path"));
            l.Add(Td("fs_write", "在 AI 工作区内写入文本文件（自动创建目录，禁止越界）。", "files",
                new Dictionary<string, object> { { "path", Prop("string", "相对路径") }, { "content", Prop("string", "文件内容") } }, "path", "content"));

            l.Add(Td("web_search", "通过网页搜索获取公开信息（返回标题、链接、摘要，最多 6 条）。", "websearch",
                new Dictionary<string, object> { { "query", Prop("string", "搜索关键词") } }, "query"));
            l.Add(Td("web_fetch", "抓取一个公开 http/https 网页并提取正文文本（最多 12000 字符）。", "webfetch",
                new Dictionary<string, object> { { "url", Prop("string", "完整网址") } }, "url"));
            l.Add(Td("search_modrinth", "在 Modrinth 搜索 Mod/整合包/资源包，可按加载器过滤。", "modrinth",
                new Dictionary<string, object> { { "query", Prop("string", "关键词") }, { "loader", Prop("string", "加载器可选：fabric / forge / neoforge / quilt") }, { "type", Prop("string", "类型可选：mod / modpack / resourcepack / shader") } }, "query"));

            l.Add(Td("list_worlds", "列出所有实例的存档（名称、版本、种子、游玩模式、最后修改时间）。", "world", null));
            l.Add(Td("predict_seed", "基于种子探索器的确定性噪声模拟，估算出生点群系/地表高度与附近结构（非真实游戏生成）。", "world",
                new Dictionary<string, object> { { "seed", Prop("string", "数字或文本种子") }, { "dimension", Prop("string", "overworld / nether / end，默认 overworld") } }, "seed"));

            l.Add(Td("create_restore_point", "创建 KCL PRO 配置还原点（备份 config.json）。", "restore",
                new Dictionary<string, object> { { "name", Prop("string", "还原点名称/备注（可选）") } }));
            l.Add(Td("list_restore_points", "列出已有还原点。", "restore", null));
            l.Add(Td("restore_restore_point", "把 KCL PRO 配置恢复到指定还原点（需传入还原点 ID）。", "restore",
                new Dictionary<string, object> { { "id", Prop("string", "还原点 ID，如 20261226-153000") } }, "id"));

            l.Add(Td("list_skills", "列出 PCL\\KCLPro\\skills 下的自定义指南（SKILL.md）。", "skills", null));
            l.Add(Td("read_skill", "只读读取指定自定义指南的 Markdown 文本。", "skills",
                new Dictionary<string, object> { { "name", Prop("string", "指南目录名或文件名") } }, "name"));
            l.Add(Td("get_guide", "获取内置排错指南全文：崩溃诊断 / Mod 与光影冲突 / 性能调优。", "guide",
                new Dictionary<string, object> { { "topic", Prop("string", "crash / mods / performance / 留空获取全部") } }));
            return l;
        }

        private static async Task<string> ExecuteToolAsync(string name, string argsJson)
        {
            try
            {
                if (!IsToolEnabled(name)) return "工具已关闭或不存在：" + name;
                var a = new Dictionary<string, object>();
                try { a = KclStore.Serializer.Deserialize<Dictionary<string, object>>(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson) ?? a; } catch { }
                string sArg(string k) { return Str(a, k); }
                int iArg(string k, int def) { object v = Get(a, k); try { return v == null ? def : Convert.ToInt32(v); } catch { return def; } }

                switch (name)
                {
                    case "list_instances": return ToolListInstances();
                    case "check_mods": return ToolCheckMods(sArg("instance"));
                    case "read_crash_logs": return ToolReadCrashLogs(sArg("instance"), iArg("lines", 80));
                    case "get_setting": return ToolGetSetting(sArg("key"), sArg("instance"));
                    case "set_setting": return ToolSetSetting(sArg("key"), sArg("value"), sArg("instance"));
                    case "get_account_info": return ToolAccountInfo();
                    case "system_info": return ToolSystemInfo();
                    case "list_processes": return ToolListProcesses();
                    case "clipboard_read": return ToolClipboardRead();
                    case "clipboard_write": return ToolClipboardWrite(sArg("text"));
                    case "fs_list": return ToolFsList(sArg("path"));
                    case "fs_read": return ToolFsRead(sArg("path"), iArg("max_chars", 6000));
                    case "fs_write": return ToolFsWrite(sArg("path"), sArg("content"));
                    case "web_search": return await ToolWebSearchAsync(sArg("query"));
                    case "web_fetch": return await ToolWebFetchAsync(sArg("url"));
                    case "search_modrinth": return await ToolSearchModrinthAsync(sArg("query"), sArg("loader"), sArg("type"));
                    case "list_worlds": return ToolListWorlds();
                    case "predict_seed": return ToolPredictSeed(sArg("seed"), sArg("dimension"));
                    case "create_restore_point": return ToolCreateRestorePoint(sArg("name"));
                    case "list_restore_points": return ToolListRestorePoints();
                    case "restore_restore_point": return ToolRestoreRestorePoint(sArg("id"));
                    case "list_skills": return ToolListSkills();
                    case "read_skill": return ToolReadSkill(sArg("name"));
                    case "get_guide": return ToolGetGuide(sArg("topic"));
                    default: return "未知工具：" + name;
                }
            }
            catch (Exception ex)
            {
                return "工具执行失败（" + name + "）：" + KclUtil.CleanError(ex);
            }
        }

        // ------------------------------------------------------------------ 工具实现

        private static ModMinecraft.McInstance FindInstance(string name)
        {
            var all = KclUtil.Instances();
            if (!string.IsNullOrWhiteSpace(name))
            {
                string n = name.Trim();
                return all.FirstOrDefault(x => string.Equals((x.Name ?? "").Trim(), n, StringComparison.OrdinalIgnoreCase))
                    ?? all.FirstOrDefault(x => (x.Name ?? "").IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? all.FirstOrDefault(x => (x.PathVersion ?? "").IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0);
            }
            return KclUtil.Selected ?? all.FirstOrDefault();
        }

        private static string ModsDir(ModMinecraft.McInstance inst)
        {
            if (inst == null) return null;
            try
            {
                string a = Path.Combine(inst.PathIndie ?? "", "mods");
                if (!string.IsNullOrEmpty(inst.PathIndie) && Directory.Exists(a)) return a;
                string b = Path.Combine(inst.PathVersion ?? "", "mods");
                if (!string.IsNullOrEmpty(inst.PathVersion) && Directory.Exists(b)) return b;
                if (!string.IsNullOrEmpty(inst.PathIndie)) return a;
            }
            catch { }
            return null;
        }

        private static string ToolListInstances()
        {
            var list = KclUtil.Instances();
            if (list.Count == 0) return "没有找到 Minecraft 实例。";
            var sb = new StringBuilder();
            sb.AppendLine("共 " + list.Count + " 个实例：");
            var sel = KclUtil.Selected;
            foreach (var ins in list.Take(60))
            {
                string md = ModsDir(ins);
                int mods = 0; try { if (md != null && Directory.Exists(md)) mods = Directory.GetFiles(md, "*.jar*").Length; } catch { }
                sb.AppendLine("- " + (ins.Name ?? "(未命名)") + " | 版本：" + (ins.Version?.ToString() ?? "?") + " | Mod：" + mods
                    + (sel != null && ReferenceEquals(sel, ins) ? " | 当前选中" : "") + " | 路径：" + (ins.PathVersion ?? "?"));
            }
            return sb.ToString();
        }

        private static string ToolCheckMods(string instanceName)
        {
            var inst = FindInstance(instanceName);
            if (inst == null) return "找不到实例，请先调用 list_instances 查看可用实例名。";
            string dir = ModsDir(inst);
            if (dir == null || !Directory.Exists(dir)) return "实例「" + inst.Name + "」没有 mods 目录（可能是原版或未安装 Mod）。";
            var files = Directory.GetFiles(dir).Select(Path.GetFileName).OrderBy(x => x).ToList();
            var enabled = files.Where(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)).ToList();
            var disabled = files.Where(f => !f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) && (f.IndexOf(".jar", StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            var sb = new StringBuilder();
            sb.AppendLine("实例：" + inst.Name + "（" + inst.Version + "）  Mods 目录：" + dir);
            sb.AppendLine("文件总数：" + files.Count + "，启用 jar：" + enabled.Count + "，禁用/备份：" + disabled.Count);
            // 重复基名
            var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in enabled)
            {
                string baseName = Regex.Replace(f, "[-_+ ]v?\\d+(\\.\\d+)*.*$", "", RegexOptions.IgnoreCase).Trim();
                if (baseName.Length == 0) baseName = f;
                List<string> g;
                if (!groups.TryGetValue(baseName, out g)) { g = new List<string>(); groups[baseName] = g; }
                g.Add(f);
            }
            var dups = groups.Where(kv => kv.Value.Count > 1).ToList();
            if (dups.Count > 0)
            {
                sb.AppendLine("⚠ 疑似重复/多版本 Mod：");
                foreach (var kv in dups.Take(15)) sb.AppendLine("  · " + kv.Key + " → " + string.Join(" ; ", kv.Value));
            }
            else sb.AppendLine("未发现同名多版本 Mod。");
            // 已知冲突对
            string all = string.Join("\n", enabled).ToLowerInvariant();
            Func<string, bool> has = key => Regex.IsMatch(all, "(^|\\W)" + Regex.Escape(key) + "\\S*\\.jar", RegexOptions.IgnoreCase);
            var conflicts = new List<string>();
            if (has("optifine") && has("sodium")) conflicts.Add("OptiFine + Sodium：渲染管线冲突，二选一。");
            if (has("optifine") && has("iris")) conflicts.Add("OptiFine + Iris：Iris 需配合 Sodium，不能与 OptiFine 共存。");
            if (has("optifabric") && has("sodium")) conflicts.Add("OptiFabric + Sodium：OptiFabric 与 Sodium 不兼容。");
            if (has("optifine") && has("embeddium")) conflicts.Add("OptiFine + Embeddium：二选一。");
            if (has("optifine") && has("rubidium")) conflicts.Add("OptiFine + Rubidium：二选一。");
            if (has("fabric-api") == false && has("sodium") && (inst.Version?.ToString() ?? "").Contains("fabric")) conflicts.Add("提示：存在 Fabric 系 Mod 但未发现 fabric-api，请确认依赖是否齐全。");
            if (conflicts.Count > 0)
            {
                sb.AppendLine("⚠ 已知冲突组合：");
                foreach (var c in conflicts) sb.AppendLine("  · " + c);
            }
            else sb.AppendLine("未命中内置的已知冲突组合。");
            if (disabled.Count > 0)
            {
                sb.AppendLine("已禁用/备份文件（前 10）：" + string.Join("、", disabled.Take(10)));
            }
            sb.AppendLine("Mod 列表（前 40）：" + string.Join("、", enabled.Take(40)) + (enabled.Count > 40 ? " …" : ""));
            return sb.ToString();
        }

        private static string ReadTail(string path, int lines, int maxChars)
        {
            try
            {
                var q = new Queue<string>();
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        q.Enqueue(line);
                        if (q.Count > lines) q.Dequeue();
                    }
                }
                string txt = string.Join("\n", q.ToArray());
                if (txt.Length > maxChars) txt = txt.Substring(txt.Length - maxChars);
                return txt;
            }
            catch (Exception ex) { return "读取失败：" + ex.Message; }
        }

        private static string ToolReadCrashLogs(string instanceName, int lines)
        {
            lines = Math.Max(20, Math.Min(200, lines));
            var inst = FindInstance(instanceName);
            string file = null;
            var candidates = new List<string>();
            if (inst != null)
            {
                if (!string.IsNullOrEmpty(inst.PathIndie))
                {
                    candidates.Add(Path.Combine(inst.PathIndie, "crash-reports"));
                    candidates.Add(Path.Combine(inst.PathIndie, "logs"));
                }
                if (!string.IsNullOrEmpty(inst.PathVersion))
                {
                    candidates.Add(Path.Combine(inst.PathVersion, "crash-reports"));
                    candidates.Add(Path.Combine(inst.PathVersion, "logs"));
                }
            }
            candidates.Add(Path.Combine(KclStore.BaseDir, "crash-reports"));
            candidates.Add(Path.Combine(KclStore.BaseDir, "logs"));
            DateTime newest = DateTime.MinValue;
            foreach (var dir in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (var f in Directory.GetFiles(dir, "*.txt", SearchOption.TopDirectoryOnly).Concat(Directory.GetFiles(dir, "*.log", SearchOption.TopDirectoryOnly)))
                    {
                        var t = File.GetLastWriteTime(f);
                        if (t > newest) { newest = t; file = f; }
                    }
                }
                catch { }
            }
            if (file == null) return "未找到崩溃报告或日志文件（实例：" + (inst != null ? inst.Name : "未确定") + "）。";
            string content = ReadTail(file, lines, 13000);
            return "实例：" + (inst != null ? inst.Name : "全局") + "\n日志文件：" + file + "（最后修改 " + newest.ToString("yyyy-MM-dd HH:mm:ss") + "）\n--- 最后 " + lines + " 行 ---\n" + content;
        }

        private static bool IsProtectedSettingKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return true;
            string k = key.ToLowerInvariant();
            return k.Contains("login") || k.Contains("token") || k.Contains("cache") || k.Contains("msjson") || k.Contains("nide") || k.Contains("secret") || k.Contains("password") || k.Contains("skinid") || k.Contains("javaall");
        }

        private static string ToolGetSetting(string key, string instanceName)
        {
            key = (key ?? "").Trim();
            if (string.IsNullOrEmpty(key)) return "缺少参数 key。";
            if (IsProtectedSettingKey(key)) return "已拒绝：该键可能包含账号凭据或外部进程配置（" + key + "）。";
            var inst = string.IsNullOrWhiteSpace(instanceName) ? null : FindInstance(instanceName);
            object v = Settings.Get(key, inst);
            return key + (inst != null ? "（实例：" + inst.Name + "）" : "") + " = " + (v == null ? "(null)" : Convert.ToString(v));
        }

        private static bool IsWritableSettingKey(string key)
        {
            if (IsProtectedSettingKey(key)) return false;
            string k = key.ToLowerInvariant();
            if (k.Contains("ram") || k.Contains("memory")) return true;
            if (k.StartsWith("ui")) return true;
            if (k.StartsWith("tool")) return true;
            if (k.StartsWith("versionargumenttitle") || k.StartsWith("versionargumentserver") || k.StartsWith("versionserver")) return true;
            if (k.StartsWith("launchargumenttitle") || k.StartsWith("launchargumentram") || k.StartsWith("launchram")) return true;
            if (k.StartsWith("versionram") || k.StartsWith("versionargumentinfo")) return true;
            if (k == "launchargumentserverip" || k == "versionargumentjavaSelect".ToLowerInvariant() || k == "launchargumentjavaselect") return true;
            return false;
        }

        private static string ToolSetSetting(string key, string value, string instanceName)
        {
            key = (key ?? "").Trim();
            if (string.IsNullOrEmpty(key)) return "缺少参数 key。";
            if (!IsWritableSettingKey(key)) return "已拒绝：键「" + key + "」不在允许修改的白名单内（仅允许内存、UI、下载、实例标题/自动进服等设置）。";
            var inst = string.IsNullOrWhiteSpace(instanceName) ? null : FindInstance(instanceName);
            if (inst == null && key.StartsWith("Version", StringComparison.OrdinalIgnoreCase)) return "修改实例级设置时必须提供存在的 instance 名称。";
            string oldVal = "";
            try { var old = Settings.Get(key, inst); oldVal = old == null ? "" : Convert.ToString(old); } catch { }
            object parsed = value ?? "";
            string boolText = (value ?? "").Trim().ToLowerInvariant();
            if (boolText == "true" || boolText == "false") parsed = boolText == "true";
            else
            {
                int iv; if (int.TryParse((value ?? "").Trim(), out iv)) parsed = iv;
                else
                {
                    double dv; if (double.TryParse((value ?? "").Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out dv)) parsed = dv;
                }
            }
            Settings.Set(key, parsed, inst);
            object now = Settings.Get(key, inst);
            return "已修改 " + key + (inst != null ? "（实例：" + inst.Name + "）" : "") + "：" + oldVal + " → " + (now == null ? "(null)" : Convert.ToString(now));
        }

        private static string ToolAccountInfo()
        {
            var sb = new StringBuilder();
            try
            {
                sb.AppendLine("登录类型 LoginType = " + Settings.Get<int>("LoginType"));
                string legacy = Settings.Get<string>("LoginLegacyName");
                if (!string.IsNullOrEmpty(legacy)) sb.AppendLine("离线名：" + legacy);
                sb.AppendLine("皮肤模式 LaunchSkinType = " + Settings.Get<int>("LaunchSkinType") + "（0 默认 / 1 Steve / 2 Alex / 3 正版 / 4 本地）");
                sb.AppendLine("纤细手臂 LaunchSkinSlim = " + Settings.Get<bool>("LaunchSkinSlim"));
                string customSkin = Path.Combine(KclStore.PclDir, "CustomSkin.png");
                sb.AppendLine("本地自定义皮肤文件：" + (File.Exists(customSkin) ? "存在（" + new FileInfo(customSkin).Length + " B）" : "不存在"));
                sb.AppendLine("说明：出于隐私，不读取任何登录 Token、正版 JSON 或密码。");
            }
            catch (Exception ex) { return "读取账号摘要失败：" + ex.Message; }
            return sb.ToString();
        }

        private static string ToolSystemInfo()
        {
            var sb = new StringBuilder();
            var mem = KclUtil.Memory();
            sb.AppendLine("系统：" + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (64 位)" : " (32 位)"));
            sb.AppendLine("CPU 逻辑核心：" + Environment.ProcessorCount);
            sb.AppendLine("内存：已用 " + mem.UsedGB.ToString("0.0") + " GB / 共 " + mem.TotalGB.ToString("0.0") + " GB，可用 " + mem.AvailGB.ToString("0.0") + " GB");
            try
            {
                var asm = typeof(Boot).Assembly;
                sb.AppendLine("KCL PRO 扩展程序集：" + asm.GetName().Name + " v" + asm.GetName().Version);
            }
            catch { }
            sb.AppendLine("启动器目录：" + KclStore.BaseDir);
            sb.AppendLine("PCL 数据目录：" + KclStore.PclDir + "，KCLPro 配置目录：" + KclStore.DataDir);
            try
            {
                var root = Path.GetPathRoot(KclStore.BaseDir);
                if (!string.IsNullOrEmpty(root))
                {
                    var di = new DriveInfo(root);
                    if (di.IsReady) sb.AppendLine("磁盘 " + root + "：可用 " + (di.AvailableFreeSpace / 1024.0 / 1024 / 1024).ToString("0.0") + " GB / 共 " + (di.TotalSize / 1024.0 / 1024 / 1024).ToString("0.0") + " GB");
                }
            }
            catch { }
            try
            {
                string javaAll = Settings.Get<string>("LaunchArgumentJavaAll");
                if (!string.IsNullOrWhiteSpace(javaAll)) sb.AppendLine("已配置 Java 列表（截断）：" + (javaAll.Length > 500 ? javaAll.Substring(0, 500) + "…" : javaAll));
            }
            catch { }
            sb.AppendLine("实例数：" + KclUtil.Instances().Count + "，存档数：" + WorldData.AllWorlds().Count);
            return sb.ToString();
        }

        private static string ToolListProcesses()
        {
            try
            {
                var list = Process.GetProcesses()
                    .Select(p => { long ws = 0; try { ws = p.WorkingSet64; } catch { } string n = ""; try { n = p.ProcessName; } catch { } return new { Name = n, WS = ws, Id = SafeId(p) }; })
                    .OrderByDescending(x => x.WS).Take(12).ToList();
                var sb = new StringBuilder("内存占用最高的进程（前 12）：\n");
                foreach (var p in list) sb.AppendLine("- " + p.Name + " | " + KclUtil.FmtBytes(p.WS) + " | PID " + p.Id);
                return sb.ToString();
            }
            catch (Exception ex) { return "枚举进程失败：" + ex.Message; }
        }

        private static int SafeId(Process p) { try { return p.Id; } catch { return 0; } }

        private static string ToolClipboardRead()
        {
            try
            {
                string t = Clipboard.ContainsText() ? Clipboard.GetText() : "";
                if (string.IsNullOrEmpty(t)) return "剪贴板为空或不含文本。";
                if (t.Length > 2000) t = t.Substring(0, 2000) + "…";
                return "剪贴板内容：\n" + t;
            }
            catch (Exception ex) { return "读取剪贴板失败：" + ex.Message; }
        }

        private static string ToolClipboardWrite(string text)
        {
            try { Clipboard.SetText(text ?? ""); return "已写入剪贴板（" + (text ?? "").Length + " 字符）。"; }
            catch (Exception ex) { return "写入剪贴板失败：" + ex.Message; }
        }

        private static string WorkspaceRoot { get { return Path.Combine(KclStore.DataDir, "ai_workspace"); } }

        private static string SafeWorkspacePath(string relative)
        {
            string root = Path.GetFullPath(WorkspaceRoot);
            Directory.CreateDirectory(root);
            string rel = (relative ?? "").Trim().TrimStart('\\', '/');
            if (rel.Length == 0) return root;
            if (Path.IsPathRooted(rel)) throw new Exception("只允许使用工作区相对路径。");
            string full = Path.GetFullPath(Path.Combine(root, rel));
            if (!(string.Equals(full, root, StringComparison.OrdinalIgnoreCase) || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new Exception("路径越界：禁止访问 AI 工作区以外的位置。");
            return full;
        }

        private static string ToolFsList(string rel)
        {
            string full = SafeWorkspacePath(rel);
            if (!Directory.Exists(full)) return "目录不存在：" + (rel ?? "/");
            var sb = new StringBuilder("AI 工作区：" + full + "\n");
            int n = 0;
            foreach (var f in Directory.GetFiles(full).Take(80)) { var fi = new FileInfo(f); sb.AppendLine("[F] " + fi.Name + "  " + KclUtil.FmtBytes(fi.Length)); n++; }
            foreach (var d in Directory.GetDirectories(full).Take(40)) { sb.AppendLine("[D] " + Path.GetFileName(d)); n++; }
            if (n == 0) sb.AppendLine("（空目录）");
            return sb.ToString();
        }

        private static string ToolFsRead(string rel, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(rel)) return "缺少参数 path。";
            string full = SafeWorkspacePath(rel);
            if (!File.Exists(full)) return "文件不存在：" + rel;
            var fi = new FileInfo(full);
            if (fi.Length > 1024 * 1024) return "文件超过 1MB，拒绝读取。";
            string text = File.ReadAllText(full, Encoding.UTF8);
            if (text.IndexOf('\0') >= 0) return "看起来是二进制文件，拒绝按文本读取。";
            maxChars = Math.Max(500, Math.Min(16000, maxChars));
            if (text.Length > maxChars) text = text.Substring(0, maxChars) + "\n…(已截断)";
            return "文件：" + full + "\n" + text;
        }

        private static string ToolFsWrite(string rel, string content)
        {
            if (string.IsNullOrWhiteSpace(rel)) return "缺少参数 path。";
            string full = SafeWorkspacePath(rel);
            if (Directory.Exists(full)) return "目标是目录，不能当文件写入。";
            if ((content ?? "").Length > 200000) return "内容超过 200000 字符上限。";
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, content ?? "", new UTF8Encoding(false));
            return "已写入：" + full + "（" + Encoding.UTF8.GetByteCount(content ?? "") + " 字节）";
        }

        private static string StripHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            try
            {
                string s = Regex.Replace(html, "<script[\\s\\S]*?</script>", " ", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, "<style[\\s\\S]*?</style>", " ", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, "<!--[\\s\\S]*?-->", " ", RegexOptions.IgnoreCase);
                s = Regex.Replace(s, "<[^>]+>", " ");
                s = WebUtility.HtmlDecode(s);
                s = Regex.Replace(s, "[ \\t\\r\\f\\v]+", " ");
                s = Regex.Replace(s, "\\n\\s*\\n+", "\n");
                return s.Trim();
            }
            catch { return html; }
        }

        private static async Task<string> ToolWebFetchAsync(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return "缺少参数 url。";
            Uri uri;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                return "只支持 http/https 公开网址。";
            var res = await HttpAsync("GET", uri.AbsoluteUri, null, null);
            if (res.Status < 200 || res.Status >= 300) return "抓取失败：" + DescribeHttpError(res);
            string body = res.Body ?? "";
            string text = Regex.IsMatch(body, "<html|<body|<div|<p[ >]", RegexOptions.IgnoreCase) ? StripHtml(body) : body;
            if (text.Length > 12000) text = text.Substring(0, 12000) + "\n…(已截断)";
            return "URL：" + uri.AbsoluteUri + "\n" + text;
        }

        private static async Task<string> ToolWebSearchAsync(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return "缺少参数 query。";
            string q = Uri.EscapeDataString(query.Trim());
            // 优先 Bing 中国站，失败回退 DuckDuckGo Lite
            string[] urls = { "https://cn.bing.com/search?q=" + q + "&setlang=zh-CN", "https://html.duckduckgo.com/html/?q=" + q };
            foreach (var u in urls)
            {
                var res = await HttpAsync("GET", u, null, new Dictionary<string, string> { { "Accept-Language", "zh-CN,zh;q=0.9,en;q=0.6" } });
                if (res.Status < 200 || res.Status >= 300 || string.IsNullOrEmpty(res.Body)) continue;
                var sb = new StringBuilder();
                try
                {
                    if (u.Contains("bing.com"))
                    {
                        var matches = Regex.Matches(res.Body, "<li[^>]*class=\"[^\"]*b_algo[^\"]*\"[\\s\\S]*?</li>", RegexOptions.IgnoreCase);
                        foreach (Match m in matches)
                        {
                            var am = Regex.Match(m.Value, "<h2[^>]*>\\s*<a[^>]*href=\"([^\"]+)\"[^>]*>([\\s\\S]*?)</a>", RegexOptions.IgnoreCase);
                            if (!am.Success) continue;
                            string link = WebUtility.HtmlDecode(am.Groups[1].Value);
                            string title = StripHtml(am.Groups[2].Value);
                            var pm = Regex.Match(m.Value, "<p[^>]*>([\\s\\S]*?)</p>", RegexOptions.IgnoreCase);
                            string snip = pm.Success ? StripHtml(pm.Groups[1].Value) : "";
                            sb.AppendLine((sb.Length / 20 + 1) + ". " + title + "\n   " + link + "\n   " + (snip.Length > 220 ? snip.Substring(0, 220) + "…" : snip));
                            if (sb.ToString().Split(new[] { "\n" }, StringSplitOptions.RemoveEmptyEntries).Length > 18) break;
                        }
                    }
                    else
                    {
                        var matches = Regex.Matches(res.Body, "class=\"result__a\"[^>]*href=\"([^\"]+)\"[^>]*>([\\s\\S]*?)</a>", RegexOptions.IgnoreCase);
                        var snips = Regex.Matches(res.Body, "class=\"result__snippet\"[^>]*>([\\s\\S]*?)</(?:a|div)>", RegexOptions.IgnoreCase);
                        for (int i = 0; i < matches.Count && i < 6; i++)
                        {
                            string link = WebUtility.HtmlDecode(matches[i].Groups[1].Value);
                            var lm = Regex.Match(link, "uddg=([^&]+)");
                            if (lm.Success) link = Uri.UnescapeDataString(lm.Groups[1].Value);
                            string title = StripHtml(matches[i].Groups[2].Value);
                            string snip = i < snips.Count ? StripHtml(snips[i].Groups[1].Value) : "";
                            sb.AppendLine((i + 1) + ". " + title + "\n   " + link + "\n   " + (snip.Length > 220 ? snip.Substring(0, 220) + "…" : snip));
                        }
                    }
                }
                catch { }
                if (sb.Length > 30) return "搜索：" + query + "\n" + sb;
            }
            return "搜索没有返回结果，可能是网络不可用或关键词过于生僻。可以尝试更换关键词，或直接用 web_fetch 抓取指定网址。";
        }

        private static async Task<string> ToolSearchModrinthAsync(string query, string loader, string pt)
        {
            if (string.IsNullOrWhiteSpace(query)) return "缺少参数 query。";
            string facets = "";
            var facetParts = new List<string>();
            string ptype = string.IsNullOrWhiteSpace(pt) ? "mod" : pt.Trim().ToLowerInvariant();
            if (ptype != "mod" && ptype != "modpack" && ptype != "resourcepack" && ptype != "shader") ptype = "mod";
            facetParts.Add("[\"project_type:" + ptype + "\"]");
            if (!string.IsNullOrWhiteSpace(loader))
            {
                string l = loader.Trim().ToLowerInvariant();
                if (l == "fabric" || l == "forge" || l == "neoforge" || l == "quilt" || l == "iris" || l == "optifine") facetParts.Add("[\"categories:" + l + "\"]");
            }
            facets = "[" + string.Join(",", facetParts) + "]";
            string url = "https://api.modrinth.com/v2/search?limit=6&index=relevance&query=" + Uri.EscapeDataString(query.Trim()) + (string.IsNullOrEmpty(facets) ? "" : "&facets=" + Uri.EscapeDataString(facets));
            var res = await HttpAsync("GET", url, null, new Dictionary<string, string> { { "User-Agent", "KCL-PRO-AI/1.3 (Minecraft launcher helper)" } });
            if (res.Status < 200 || res.Status >= 300) return "Modrinth 搜索失败：" + DescribeHttpError(res);
            var root = ParseDict(res.Body);
            var hits = AsArr(Get(root, "hits"));
            if (hits.Length == 0) return "Modrinth 没有找到匹配「" + query + "」的结果。";
            var sb = new StringBuilder("Modrinth 搜索结果（" + query + "）：\n");
            int i = 1;
            foreach (var h in hits)
            {
                var hd = AsDict(h);
                string title = Str(hd, "title");
                string slug = Str(hd, "slug");
                string desc = Str(hd, "description");
                string author = Str(hd, "author");
                long dl = 0; try { dl = Convert.ToInt64(Get(hd, "downloads") ?? 0); } catch { }
                sb.AppendLine(i + ". " + title + " — " + author + " · 下载 " + dl.ToString("N0"));
                sb.AppendLine("   https://modrinth.com/" + ptype + "/" + slug);
                if (desc.Length > 200) desc = desc.Substring(0, 200) + "…";
                sb.AppendLine("   " + desc);
                i++;
            }
            return sb.ToString();
        }

        private static string ToolListWorlds()
        {
            try
            {
                WorldData.Invalidate();
                var list = WorldData.AllWorlds();
                if (list.Count == 0) return "没有找到存档（会扫描所有实例的 saves 目录）。";
                var sb = new StringBuilder("共 " + list.Count + " 个存档（按最后修改排序，前 25）：\n");
                foreach (var w in list.Take(25))
                {
                    sb.AppendLine("- " + (w.Name ?? w.FolderName) + " | 实例：" + (w.Instance != null ? w.Instance.Name : "?") + " | 版本：" + (w.VersionName ?? w.LevelVersion ?? "?")
                        + " | 模式：" + (w.GameMode ?? "?") + " | 种子：" + w.Seed + " | 最后修改：" + w.LastWrite.ToString("yyyy-MM-dd HH:mm"));
                }
                return sb.ToString();
            }
            catch (Exception ex) { return "读取存档列表失败：" + ex.Message; }
        }

        private static string ToolPredictSeed(string seedText, string dimension)
        {
            if (string.IsNullOrWhiteSpace(seedText)) return "缺少参数 seed。";
            string dim = (dimension ?? "overworld").Trim().ToLowerInvariant();
            if (dim != "overworld" && dim != "nether" && dim != "end") dim = "overworld";
            long seed = SeedEngine.ParseSeed(seedText.Trim());
            var sb = new StringBuilder();
            sb.AppendLine("⚠ 以下为确定性噪声模拟估算，仅用于探索灵感，不等同于 Minecraft 真实世界生成。");
            sb.AppendLine("种子文本：" + seedText.Trim() + " → 数值 " + seed);
            string biome;
            SeedEngine.BiomeColorAt(seed, 0, 0, out biome);
            double sy = SeedEngine.SurfaceY(seed, 0, 0);
            sb.AppendLine("估算出生点附近：群系 " + (biome ?? "?") + "，地表 Y≈" + sy.ToString("0"));
            var structs = SeedEngine.FindStructures(seed, dim);
            if (structs == null || structs.Count == 0) sb.AppendLine("未在估算范围内找到 " + dim + " 的结构点。");
            else
            {
                sb.AppendLine("估算结构点（" + dim + "，共 " + structs.Count + "，按距离原点由近到远前 15）：");
                foreach (var s in structs.OrderBy(x => (long)x.X * x.X + (long)x.Z * x.Z).Take(15))
                {
                    sb.AppendLine("- " + s.Type + (string.IsNullOrEmpty(s.Label) ? "" : "（" + s.Label + "）") + " @ X=" + s.X + " Z=" + s.Z + "  /tp " + s.X + " " + Math.Max(64, s.Y) + " " + s.Z);
                }
            }
            return sb.ToString();
        }

        private static string RestoreDir { get { return Path.Combine(KclStore.DataDir, "restorepoints"); } }

        private static string ToolCreateRestorePoint(string name)
        {
            Directory.CreateDirectory(RestoreDir);
            string id = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string dir = Path.Combine(RestoreDir, id);
            int suffix = 1;
            while (Directory.Exists(dir)) { id = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + suffix; dir = Path.Combine(RestoreDir, id); suffix++; }
            Directory.CreateDirectory(dir);
            string cfgPath = Path.Combine(KclStore.DataDir, "config.json");
            if (File.Exists(cfgPath)) File.Copy(cfgPath, Path.Combine(dir, "config.json"), true);
            File.WriteAllText(Path.Combine(dir, "meta.txt"), (name ?? "").Trim() + "\n" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), new UTF8Encoding(false));
            return "已创建还原点：" + id + (string.IsNullOrWhiteSpace(name) ? "" : "（" + name.Trim() + "）") + "，备份文件：" + (File.Exists(cfgPath) ? "config.json" : "（配置尚未生成）");
        }

        private static string ToolListRestorePoints()
        {
            if (!Directory.Exists(RestoreDir)) return "尚无还原点。";
            var dirs = Directory.GetDirectories(RestoreDir).OrderByDescending(d => Path.GetFileName(d)).Take(30).ToList();
            if (dirs.Count == 0) return "尚无还原点。";
            var sb = new StringBuilder("还原点列表（最多 30 条）：\n");
            foreach (var d in dirs)
            {
                string id = Path.GetFileName(d);
                string meta = "";
                try { meta = File.ReadAllText(Path.Combine(d, "meta.txt"), Encoding.UTF8).Replace("\r", "").Replace("\n", " · "); } catch { }
                sb.AppendLine("- " + id + (string.IsNullOrWhiteSpace(meta) ? "" : " — " + meta));
            }
            return sb.ToString();
        }

        private static string ToolRestoreRestorePoint(string id)
        {
            id = (id ?? "").Trim();
            if (string.IsNullOrEmpty(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains("..")) return "无效的还原点 ID。";
            string dir = Path.Combine(RestoreDir, id);
            string backed = Path.Combine(dir, "config.json");
            if (!Directory.Exists(dir) || !File.Exists(backed)) return "找不到还原点：" + id;
            string cfgPath = Path.Combine(KclStore.DataDir, "config.json");
            File.Copy(backed, cfgPath, true);
            KclStore.Reload();
            try { HomePreset.Invalidate(); } catch { }
            return "已从还原点 " + id + " 恢复 KCL PRO 配置（config.json），配置已重新加载。";
        }

        private static string SkillsDir { get { return Path.Combine(KclStore.DataDir, "skills"); } }

        private static string ToolListSkills()
        {
            if (!Directory.Exists(SkillsDir)) return "尚无自定义指南。把 Markdown 放到 " + SkillsDir + "\\<名称>\\SKILL.md 即可被读取。";
            var entries = new List<string>();
            foreach (var d in Directory.GetDirectories(SkillsDir))
            {
                string md = Path.Combine(d, "SKILL.md");
                if (File.Exists(md)) entries.Add("- " + Path.GetFileName(d) + "（SKILL.md）");
            }
            foreach (var f in Directory.GetFiles(SkillsDir, "*.md")) entries.Add("- " + Path.GetFileName(f));
            if (entries.Count == 0) return "skills 目录为空。";
            return "可用自定义指南：\n" + string.Join("\n", entries);
        }

        private static string ToolReadSkill(string name)
        {
            name = (name ?? "").Trim();
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains("..")) return "无效的指南名称。";
            string root = Path.GetFullPath(SkillsDir);
            if (!Directory.Exists(root)) return "尚无自定义指南目录。";
            string path = null;
            string dirPath = Path.Combine(root, name, "SKILL.md");
            if (File.Exists(dirPath)) path = dirPath;
            else
            {
                string f = Path.Combine(root, name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? name : name + ".md");
                if (File.Exists(f)) path = f;
            }
            if (path == null) return "找不到指南：" + name + "。可调用 list_skills 查看。";
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return "路径越界，已拒绝。";
            string text = File.ReadAllText(full, Encoding.UTF8);
            if (text.Length > 10000) text = text.Substring(0, 10000) + "\n…(已截断)";
            return "自定义指南：" + name + "\n（仅读取 Markdown 文本，不执行其中任何脚本）\n" + text;
        }

        private static string ToolGetGuide(string topic)
        {
            string t = (topic ?? "").Trim().ToLowerInvariant();
            string all =
                "【一、崩溃诊断】\n" +
                "1) 先 read_crash_logs 获取最新 crash-reports/*.txt 或 logs/latest.log 尾部。\n" +
                "2) 寻找第一条 Caused by / Exception in thread \"main\" / Mixin apply failed / NoClassDefFoundError / NoSuchMethodError / UnsupportedClassVersionError / GL error / OutOfMemoryError。\n" +
                "3) NoClassDefFoundError 常为缺前置或版本不匹配；Mixin 报错多为 Mod 与 MC/加载器版本不符；UnsupportedClassVersionError 为 Java 版本过低（1.17+ 需 Java 17/21）。\n" +
                "4) 建议逐半禁 Mod 二分定位，并保留最新日志原文片段。\n\n" +
                "【二、Mod 与光影冲突】\n" +
                "1) 用 check_mods 查重复版本与已知冲突：OptiFine 与 Sodium/Iris/Embeddium/Rubidium 不可混用；OptiFabric 与 Sodium 冲突。\n" +
                "2) 检查 MC 版本、加载器（Fabric/Forge/NeoForge）与 Mod 是否一致，Fabric 需 fabric-api，Forge 注意 Mixin 版本。\n" +
                "3) 光影需要 Iris（Fabric/NeoForge）或 Oculus（Forge）；旧版可用 OptiFine。光影包与 MC 版本也要匹配。\n" +
                "4) 先禁用全部 Mod 验证原版能启动，再分批开启快速定位。\n\n" +
                "【三、性能调优】\n" +
                "1) system_info 查看总内存与可用内存；8GB 机器建议游戏分配 2–4GB，16GB 建议 4–6GB，切勿占满物理内存。\n" +
                "2) Java：MC 1.17+ 用 Java 17/21（64 位），1.16 及以下用 Java 8；32 位 Java 无法分配超过约 1.5GB。\n" +
                "3) 客户端优化：Sodium + Lithium + FerriteCore + ImmediatelyFast + EntityCulling；Forge 可换 Embeddium + Oculus。\n" +
                "4) 降低渲染距离、阴影分辨率、模拟距离与实体渲染；关闭 Fancy 云和动态光源。\n" +
                "5) 启动器侧可开启性能模式、降低视频/透明效果开销，并关闭无用后台程序。\n\n" +
                "【四、设置与还原】\n" +
                "1) 改内存/UI 等设置前先用 create_restore_point 建还原点；写坏后 restore_restore_point 可恢复 config.json。\n" +
                "2) get_setting / set_setting 仅支持白名单键，账号与凭据键一律拒绝。\n";
            if (t.Length == 0) return all;
            if (t.Contains("crash") || t.Contains("崩")) return all.Substring(0, all.IndexOf("【二", StringComparison.Ordinal));
            if (t.Contains("mod") || t.Contains("光影") || t.Contains("冲突")) return all.Substring(all.IndexOf("【二", StringComparison.Ordinal), all.IndexOf("【三", StringComparison.Ordinal) - all.IndexOf("【二", StringComparison.Ordinal));
            if (t.Contains("perf") || t.Contains("性能") || t.Contains("卡")) return all.Substring(all.IndexOf("【三", StringComparison.Ordinal), all.IndexOf("【四", StringComparison.Ordinal) - all.IndexOf("【三", StringComparison.Ordinal));
            return all;
        }
    }
}