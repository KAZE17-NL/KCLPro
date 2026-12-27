using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace KclGlass
{
    /// <summary>
    /// 把“更多 → 反馈”的入口替换成 KCL PRO 自己的反馈弹窗：
    /// 官方 QQ 群与作者 QQ 两个一键入口，点击直接打开对应 QQ 加群/加好友页面。
    /// </summary>
    internal static class Feedback
    {
        private const string QqGroupUrl = "https://qm.qq.com/q/iaVUDksk1O";
        private const string AuthorQqUrl = "https://qm.qq.com/q/uySj1NkcmI";

        private static readonly HashSet<FrameworkElement> Hooked = new HashSet<FrameworkElement>();

        public static void HookPage(FrameworkElement page)
        {
            if (page == null || Hooked.Contains(page)) return;
            try
            {
                Hooked.Add(page);
                page.PreviewMouseLeftButtonUp += OnPreviewMouseLeftButtonUp;
                Boot.Log("feedback: page hooked");
            }
            catch (Exception ex) { Boot.Log("feedback hook: " + ex.Message); }
        }

        private static void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            try
            {
                var page = sender as FrameworkElement;
                if (page == null) return;
                FrameworkElement item = GetMember(page, "ItemFeedback") as FrameworkElement;
                if (item == null) item = page.FindName("ItemFeedback") as FrameworkElement;
                if (item == null) return;
                var source = e.OriginalSource as DependencyObject;
                if (!IsInside(item, source)) return;

                // 在隧道阶段拦截，早于 MyListItem 自身的点击处理，PCL 原生的“无法提交反馈”弹窗不会出现
                e.Handled = true;
                ShowFeedbackDialog();
            }
            catch (Exception ex) { Boot.Log("feedback click: " + ex.Message); }
        }

        private static void ShowFeedbackDialog()
        {
            string caption =
                "感谢使用 KCL PRO！\r\n\r\n" +
                "如果遇到 Bug、有功能建议，或想第一时间获取后续更新，欢迎通过以下方式联系作者：\r\n" +
                "· QQ 群：KCLPro 已推出正式版，加入 QQ 群查看更多内容！\r\n" +
                "· 作者 QQ：添加作者 QQ，直接反馈问题与建议。\r\n\r\n" +
                "点击下方按钮，即可一键打开对应的 QQ 群或作者 QQ 页面。";

            int result = PCL.ModMain.MyMsgBox(caption, "反馈与交流", "QQ群", "作者QQ", "取消", false, true, false);
            if (result == 1) HomePreset.OpenLink(QqGroupUrl, "正在打开 KCL PRO 官方 QQ 群……");
            else if (result == 2) HomePreset.OpenLink(AuthorQqUrl, "正在打开作者 QQ……");
        }

        private static bool IsInside(DependencyObject ancestor, DependencyObject node)
        {
            DependencyObject cur = node;
            while (cur != null)
            {
                if (ReferenceEquals(cur, ancestor)) return true;
                DependencyObject parent = null;
                try { parent = VisualTreeHelper.GetParent(cur); } catch { }
                if (parent == null)
                {
                    try { parent = LogicalTreeHelper.GetParent(cur); } catch { }
                }
                cur = parent;
            }
            return false;
        }

        private static object GetMember(object obj, string name)
        {
            if (obj == null) return null;
            try
            {
                Type t = obj.GetType();
                PropertyInfo p = t.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (p != null) return p.GetValue(obj, null);
                FieldInfo f = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f != null) return f.GetValue(obj);
            }
            catch { }
            return null;
        }
    }
}