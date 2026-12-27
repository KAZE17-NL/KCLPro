using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace KclGlass
{
    /// <summary>
    /// 自动补全前置 Mod（纯反射，避免编译期依赖 PCLCS 枚举程序集）：
    /// 下载页模组版本列表点击某个版本 → 若该版本带前置依赖，弹出 KCL PRO 实时液态玻璃提示框
    /// （自动补全前置 · 一并安装 / 不用了）。
    /// “一并安装”把主 Mod 与前置一起下载到默认 mods 文件夹，已存在的前置自动跳过；
    /// “不用了”保持 PCL 原生行为，只下载主 Mod。
    /// </summary>
    internal static class ModDeps
    {
        private static readonly ConditionalWeakTable<FrameworkElement, object> _hooked =
            new ConditionalWeakTable<FrameworkElement, object>();

        private static readonly Assembly PclAsm = typeof(PCL.ModMain).Assembly;

        public static void HookDetailPage(FrameworkElement page)
        {
            try
            {
                object dummy;
                if (_hooked.TryGetValue(page, out dummy)) return;
                _hooked.Add(page, page);

                var panResults = GetField(page, "PanResults") as StackPanel;
                if (panResults == null) panResults = page.FindName("PanResults") as StackPanel;
                if (panResults == null) { Boot.Log("moddeps: PanResults not found"); return; }

                panResults.PreviewMouseLeftButtonUp += (s, e) =>
                {
                    try { OnResultsClick(page, e); }
                    catch (Exception ex) { Boot.Log("moddeps click: " + ex); }
                };
                Boot.Log("moddeps: hook installed on PanResults");
            }
            catch (Exception ex) { Boot.Log("moddeps hook: " + ex.Message); }
        }

        // ---------------------------------------------------------------- reflection helpers

        private static object GetField(object obj, string name)
        {
            if (obj == null) return null;
            FieldInfo f = obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return f == null ? null : f.GetValue(obj);
        }

        private static object GetProp(object obj, string name)
        {
            if (obj == null) return null;
            PropertyInfo p = obj.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return p == null ? null : p.GetValue(obj, null);
        }

        private static object StaticProp(Type t, string name)
        {
            try
            {
                PropertyInfo p = t.GetProperty(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return p == null ? null : p.GetValue(null, null);
            }
            catch { return null; }
        }

        private static object StaticField(Type t, string name)
        {
            try
            {
                FieldInfo f = t.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                return f == null ? null : f.GetValue(null);
            }
            catch { return null; }
        }

        private static string AsStr(object o) { return o as string ?? (o == null ? null : o.ToString()); }
        private static int AsInt(object o) { try { return Convert.ToInt32(o); } catch { return 0; } }

        private static IList AsList(object o)
        {
            var l = o as IList;
            if (l != null) return l;
            var e = o as IEnumerable;
            if (e == null) return null;
            var list = new ArrayList();
            foreach (object x in e) list.Add(x);
            return list;
        }

        private static T FindAncestor<T>(DependencyObject d) where T : DependencyObject
        {
            while (d != null)
            {
                var t = d as T;
                if (t != null) return t;
                d = VisualTreeHelper.GetParent(d);
            }
            return null;
        }

        private static bool IsInsideButton(DependencyObject source, DependencyObject stopAt)
        {
            var d = source;
            while (d != null && !ReferenceEquals(d, stopAt))
            {
                if (d is ButtonBase) return true;
                d = VisualTreeHelper.GetParent(d);
            }
            return false;
        }

        private static Type FindPclType(string nestedName)
        {
            string full = "PCL." + nestedName;
            Type t = PclAsm.GetType(full);
            if (t != null) return t;
            return PclAsm.GetTypes().FirstOrDefault(x => x.Name == nestedName);
        }

        // ---------------------------------------------------------------- click handling

        private static void OnResultsClick(FrameworkElement page, System.Windows.Input.MouseButtonEventArgs e)
        {
            var src = e.OriginalSource as DependencyObject;
            if (src == null) return;
            var item = FindAncestor<PCL.MyListItem>(src);
            if (item == null || item.Tag == null) return;
            if (IsInsideButton(src, item)) return; // “另存为”等图标按钮交给 PCL 原逻辑

            object rv = item.Tag;
            if (rv.GetType().Name != "ResourceVersion") return;
            if (AsInt(GetField(rv, "ResourceType")) != 1) return; // 仅 Mod
            IList deps = AsList(GetField(rv, "Dependencies"));
            if (deps == null || deps.Count == 0) return;

            // 吃掉本次点击，阻止 PCL 直接弹出“另存为”
            e.Handled = true;

            object project = GetField(page, "Project");
            if (project == null)
            {
                InvokeOriginalSave(page, item);
                return;
            }

            var depNames = new List<string>();
            foreach (object depId in deps) depNames.Add(ResolveProjectName(AsStr(depId)));
            string caption = "检测到该 Mod 需要 " + deps.Count + " 个前置：" + string.Join("、", depNames) + "。\n\n" +
                             "要一并下载这些前置吗？下载时会自动跳过保存位置中已存在的前置。";

            int result;
            try
            {
                // 复用 KCL PRO 已改造为实时液态玻璃的 PCL 消息框
                result = PCL.ModMain.MyMsgBox(caption, "自动补全前置", "一并安装", "不用了", "", false, true, false);
            }
            catch (Exception ex)
            {
                Boot.Log("moddeps msgbox: " + ex.Message);
                result = 2;
            }

            if (result != 1)
            {
                InvokeOriginalSave(page, item);
                return;
            }

            InstallAll(project, rv);
        }

        private static void InvokeOriginalSave(FrameworkElement page, PCL.MyListItem item)
        {
            try
            {
                MethodInfo mi = page.GetType().GetMethod("Save_Click", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (mi != null) mi.Invoke(page, new object[] { item, new RoutedEventArgs() });
            }
            catch (Exception ex) { Boot.Log("moddeps original save: " + ex.Message); }
        }

        private static IDictionary GetProjectCache()
        {
            return StaticField(typeof(PCL.ResourceProject), "Cache") as IDictionary;
        }

        private static object GetProjectById(string depId)
        {
            try
            {
                IDictionary cache = GetProjectCache();
                if (cache != null && cache.Contains(depId)) return cache[depId];
            }
            catch { }
            return null;
        }

        private static string ResolveProjectName(string depId)
        {
            object proj = GetProjectById(depId);
            if (proj != null)
            {
                string n = AsStr(GetProp(proj, "TranslatedName"));
                if (!string.IsNullOrEmpty(n)) return n;
                n = AsStr(GetField(proj, "RawName"));
                if (!string.IsNullOrEmpty(n)) return n;
            }
            return depId;
        }

        // ---------------------------------------------------------------- default folder

        private static string ResolveModFolder(object project, object rv)
        {
            object rtype = GetField(rv, "ResourceType");
            // 1) 上次用户选择过的保存文件夹
            try
            {
                object cachedObj = StaticField(typeof(PCL.PageDownloadResourceDetail), "CachedFolder");
                var dict = cachedObj as IDictionary;
                if (dict != null && dict.Contains(rtype))
                {
                    string f = AsStr(dict[rtype]);
                    if (!string.IsNullOrEmpty(f)) return f;
                }
            }
            catch { }

            // 2) 当前选中的游戏版本（若版本 / 加载器匹配）
            try
            {
                Type mcType = typeof(PCL.ModMinecraft);
                object sel = StaticProp(mcType, "McInstanceSelected");
                if (sel != null && IsCompatible(sel, rv, project))
                {
                    string p = AsStr(GetProp(sel, "PathIndie")) + "mods\\";
                    Directory.CreateDirectory(p);
                    return p;
                }
            }
            catch { }

            // 3) 查找一个兼容的已安装版本
            try
            {
                object mapObj = StaticField(typeof(PCL.ModMinecraft), "McInstanceList");
                var map = mapObj as IDictionary;
                if (map != null)
                {
                    foreach (DictionaryEntry kv in map)
                    {
                        IList list = AsList(kv.Value);
                        if (list == null) continue;
                        foreach (object inst in list)
                        {
                            if (inst != null && IsCompatible(inst, rv, project))
                            {
                                string p = AsStr(GetProp(inst, "PathIndie")) + "mods\\";
                                Directory.CreateDirectory(p);
                                return p;
                            }
                        }
                    }
                }
            }
            catch { }

            // 4) 兜底：当前 .minecraft 根目录 / mods
            string root = null;
            try { root = AsStr(StaticProp(typeof(PCL.ModMinecraft), "McFolderSelected")); } catch { }
            if (string.IsNullOrEmpty(root)) root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".minecraft");
            string fallback = Path.Combine(root, "mods");
            try { Directory.CreateDirectory(fallback); } catch { }
            return fallback.EndsWith("\\") ? fallback : fallback + "\\";
        }

        private static bool IsCompatible(object inst, object rv, object project)
        {
            try
            {
                if (inst == null) return false;
                object ver = GetProp(inst, "Version");
                if (ver == null) return false;
                string vanilla = AsStr(GetProp(ver, "VanillaName")) ?? "";
                IList games = AsList(GetField(rv, "GameVersions"));
                bool gameOk = true;
                if (games != null && games.Count > 0)
                {
                    gameOk = false;
                    foreach (object g in games)
                    {
                        string gs = AsStr(g) ?? "";
                        if (string.Equals(gs, vanilla, StringComparison.OrdinalIgnoreCase) ||
                            gs.StartsWith(vanilla, StringComparison.OrdinalIgnoreCase) ||
                            vanilla.StartsWith(gs, StringComparison.OrdinalIgnoreCase)) { gameOk = true; break; }
                    }
                }
                if (!gameOk) return false;

                int wantLoaders = AsInt(GetField(rv, "ModLoaders"));
                if (wantLoaders == 0 && project != null) wantLoaders = AsInt(GetField(project, "ModLoaders"));
                if (wantLoaders != 0)
                {
                    int have = AsInt(GetProp(ver, "ModLoaders"));
                    if (have != 0 && (have & wantLoaders) == 0) return false;
                }
                return true;
            }
            catch { return false; }
        }

        // ---------------------------------------------------------------- install

        private static void InstallAll(object project, object rv)
        {
            string folder = ResolveModFolder(project, rv);
            try
            {
                object cachedObj = StaticField(typeof(PCL.PageDownloadResourceDetail), "CachedFolder");
                var dict = cachedObj as IDictionary;
                if (dict != null) dict[GetField(rv, "ResourceType")] = folder;
            }
            catch { }

            var targetGames = new List<string>();
            IList gs = AsList(GetField(rv, "GameVersions"));
            if (gs != null) foreach (object g in gs) { string s = AsStr(g); if (!string.IsNullOrEmpty(s)) targetGames.Add(s); }
            int targetLoaders = AsInt(GetField(rv, "ModLoaders"));
            if (targetLoaders == 0 && project != null) targetLoaders = AsInt(GetField(project, "ModLoaders"));
            object platform = project != null ? GetField(project, "Platform") : null;

            try { PCL.ModMain.Hint("正在解析前置模组，请稍候……", PCL.ModMain.HintType.Blue, true); } catch { }

            Task.Run(() =>
            {
                var ordered = new List<object>();
                var skippedExisting = new List<string>();
                var unresolved = new List<string>();
                var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var queuedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                ordered.Add(rv);
                string mainId = AsStr(GetField(rv, "Id")) ?? "";
                string mainFile = AsStr(GetField(rv, "FileName")) ?? "";
                if (mainFile.Length > 0) queuedFiles.Add(mainFile);

                var pending = new Queue<Tuple<string, int>>();
                foreach (object d in AsList(GetField(rv, "Dependencies"))) pending.Enqueue(Tuple.Create(AsStr(d), 1));

                while (pending.Count > 0)
                {
                    var cur = pending.Dequeue();
                    string depId = cur.Item1;
                    int depth = cur.Item2;
                    if (string.IsNullOrEmpty(depId) || depId == mainId) continue;
                    if (!seenIds.Add(depId)) continue;

                    object best = null;
                    try
                    {
                        MethodInfo fromMi = typeof(PCL.ResourceVersion).GetMethods(BindingFlags.Static | BindingFlags.Public)
                            .FirstOrDefault(m => m.Name == "FromProjectId" && m.GetParameters().Length == 3);
                        if (fromMi != null)
                        {
                            object filesObj = fromMi.Invoke(null, new object[] { depId, platform, false });
                            IList files = AsList(filesObj);
                            if (files != null && files.Count > 0)
                            {
                                DateTime bestDate = DateTime.MinValue;
                                foreach (object f in files)
                                {
                                    if (f == null) continue;
                                    if (AsInt(GetField(f, "ResourceType")) != 1) continue;
                                    if (string.IsNullOrEmpty(AsStr(GetField(f, "FileName")))) continue;
                                    IList urls = AsList(GetField(f, "DownloadUrls"));
                                    if (urls == null || urls.Count == 0) continue;
                                    if (!MatchesGame(f, targetGames)) continue;
                                    if (!MatchesLoader(f, targetLoaders)) continue;
                                    bool release = AsInt(GetField(f, "ReleaseType")) == 0;
                                    DateTime dt = DateTime.MinValue;
                                    try { dt = (DateTime)GetField(f, "ReleaseDate"); } catch { }
                                    if (best == null ||
                                        (release && AsInt(GetField(best, "ReleaseType")) != 0) ||
                                        (release == (AsInt(GetField(best, "ReleaseType")) == 0) && dt > bestDate))
                                    {
                                        best = f; bestDate = dt;
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception ex) { Boot.Log("moddeps resolve " + depId + ": " + ex.Message); }

                    if (best == null) { unresolved.Add(ResolveProjectName(depId)); continue; }

                    string bestFile = AsStr(GetField(best, "FileName")) ?? ("dep-" + depId + ".jar");
                    string full = Path.Combine(folder, bestFile);
                    if (File.Exists(full) || !queuedFiles.Add(bestFile))
                    {
                        skippedExisting.Add(ResolveProjectName(depId));
                        continue;
                    }
                    ordered.Add(best);

                    if (depth < 3)
                    {
                        IList subDeps = AsList(GetField(best, "Dependencies"));
                        if (subDeps != null)
                            foreach (object sub in subDeps)
                            {
                                string s = AsStr(sub);
                                if (!string.IsNullOrEmpty(s) && !seenIds.Contains(s)) pending.Enqueue(Tuple.Create(s, depth + 1));
                            }
                    }
                }

                Application.Current.Dispatcher.BeginInvoke(new Action(() =>
                {
                    try { StartDownload(project, rv, ordered, folder, skippedExisting, unresolved); }
                    catch (Exception ex)
                    {
                        Boot.Log("moddeps start: " + ex);
                        try { PCL.ModMain.Hint("下载前置失败：" + ex.Message, PCL.ModMain.HintType.Red, true); } catch { }
                    }
                }));
            });
        }

        private static bool MatchesGame(object f, List<string> targetGames)
        {
            if (targetGames == null || targetGames.Count == 0) return true;
            IList fg = AsList(GetField(f, "GameVersions"));
            if (fg == null || fg.Count == 0) return false;
            foreach (object g in fg)
            {
                string s = AsStr(g) ?? "";
                foreach (string t in targetGames)
                    if (string.Equals(s, t, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool MatchesLoader(object f, int targetLoaders)
        {
            if (targetLoaders == 0) return true;
            int have = AsInt(GetField(f, "ModLoaders"));
            if (have == 0) return true;
            return (have & targetLoaders) != 0;
        }

        private static void StartDownload(object project, object rv, List<object> ordered, string folder,
            List<string> skippedExisting, List<string> unresolved)
        {
            Type netFileType = FindPclType("ModNet+NetFile");
            Type loaderDownloadType = FindPclType("ModNet+LoaderDownload");
            Type loaderBaseType = FindPclType("ModLoader+LoaderBase");
            Type loaderComboOpen = PclAsm.GetTypes().FirstOrDefault(t => t.Name == "LoaderCombo`1" && t.IsGenericTypeDefinition);
            if (netFileType == null || loaderDownloadType == null || loaderBaseType == null || loaderComboOpen == null)
            {
                Boot.Log("moddeps: PCL loader types not found");
                return;
            }

            var netFiles = Array.CreateInstance(netFileType, 0);
            var list = new List<object>();
            int depCount = 0;
            foreach (object f in ordered)
            {
                try
                {
                    string file = AsStr(GetField(f, "FileName"));
                    IList urls = AsList(GetField(f, "DownloadUrls"));
                    if (string.IsNullOrEmpty(file) || urls == null || urls.Count == 0) continue;
                    string local = Path.Combine(folder, file);
                    MethodInfo toNet = f.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public)
                        .FirstOrDefault(m => m.Name == "ToNetFile" && m.GetParameters().Length == 4);
                    if (toNet == null) continue;
                    ParameterInfo[] ps = toNet.GetParameters();
                    object tid = ps[3].ParameterType.IsEnum ? Enum.ToObject(ps[3].ParameterType, 0) : null;
                    object nf = toNet.Invoke(f, new object[] { local, null, null, tid });
                    if (nf != null) { list.Add(nf); if (!ReferenceEquals(f, rv)) depCount++; }
                }
                catch (Exception ex) { Boot.Log("moddeps netfile: " + ex.Message); }
            }
            if (list.Count == 0)
            {
                try { PCL.ModMain.Hint("没有可下载的文件", PCL.ModMain.HintType.Red, true); } catch { }
                return;
            }
            netFiles = Array.CreateInstance(netFileType, list.Count);
            for (int i = 0; i < list.Count; i++) netFiles.SetValue(list[i], i);

            string pname = project != null ? (AsStr(GetProp(project, "TranslatedName")) ?? AsStr(GetField(project, "RawName")) ?? "") : "";
            string name = "下载 Mod" + (depCount > 0 ? "及 " + depCount + " 个前置" : "") + "：" + pname + " ";

            ConstructorInfo ldCtor = loaderDownloadType.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 2);
            if (ldCtor == null) { Boot.Log("moddeps: LoaderDownload ctor not found"); return; }
            object loader = ldCtor.Invoke(new object[] { "下载文件", netFiles });
            SetProp(loader, "ProgressWeight", 6.0);
            SetProp(loader, "Block", true);

            object loaderArr = Array.CreateInstance(loaderBaseType, 1);
            ((Array)loaderArr).SetValue(loader, 0);
            Type comboType = loaderComboOpen.MakeGenericType(typeof(int));
            ConstructorInfo comboctor = comboType.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 2);
            if (comboctor == null) { Boot.Log("moddeps: LoaderCombo ctor not found"); return; }
            object combo = comboctor.Invoke(new object[] { name, loaderArr });

            try
            {
                MethodInfo hintOnly = typeof(PCL.ModDownloadLib).GetMethod("LoaderStateChangedHintOnly", BindingFlags.Static | BindingFlags.Public);
                PropertyInfo onState = loaderBaseType.GetProperty("OnStateChanged", BindingFlags.Instance | BindingFlags.Public);
                if (hintOnly != null && onState != null)
                {
                    Delegate d = Delegate.CreateDelegate(onState.PropertyType, hintOnly);
                    onState.SetValue(combo, d, null);
                }
            }
            catch (Exception ex) { Boot.Log("moddeps onstate: " + ex.Message); }

            MethodInfo startMi = loaderBaseType.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public);
            if (startMi != null) startMi.Invoke(combo, new object[] { 1, false });

            try
            {
                MethodInfo addMi = typeof(PCL.ModLoader).GetMethods(BindingFlags.Static | BindingFlags.Public)
                    .FirstOrDefault(m => m.Name == "LoaderTaskbarAdd" && m.IsGenericMethodDefinition);
                if (addMi != null) addMi.MakeGenericMethod(typeof(int)).Invoke(null, new object[] { combo });
            }
            catch (Exception ex) { Boot.Log("moddeps taskbar: " + ex.Message); }

            try
            {
                object frm = StaticProp(typeof(PCL.ModMain), "FrmMain");
                if (frm != null)
                {
                    PropertyInfo p = frm.GetType().GetProperty("BtnExtraDownload", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    object btn = p != null ? p.GetValue(frm, null) : null;
                    if (btn != null)
                    {
                        MethodInfo show = btn.GetType().GetMethod("ShowRefresh", BindingFlags.Instance | BindingFlags.Public);
                        MethodInfo rib = btn.GetType().GetMethod("Ribble", BindingFlags.Instance | BindingFlags.Public);
                        if (show != null) show.Invoke(btn, null);
                        if (rib != null) rib.Invoke(btn, null);
                    }
                }
            }
            catch { }

            string msg = "已开始下载：" + pname;
            if (depCount > 0) msg += "（含 " + depCount + " 个前置）";
            if (skippedExisting.Count > 0) msg += "，已存在跳过：" + string.Join("、", skippedExisting.Distinct());
            if (unresolved.Count > 0) msg += "；未找到适配版本：" + string.Join("、", unresolved.Distinct());
            try { PCL.ModMain.Hint(msg, unresolved.Count > 0 ? PCL.ModMain.HintType.Blue : PCL.ModMain.HintType.Green, true); } catch { }
            Boot.Log("moddeps: " + msg + " -> " + folder);
        }

        private static void SetProp(object obj, string name, object val)
        {
            try
            {
                PropertyInfo p = obj.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null && p.CanWrite) p.SetValue(obj, val, null);
            }
            catch { }
        }
    }
}