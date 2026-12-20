using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DragonQuota
{
    internal sealed partial class TelemetryPanel
    {
        // Keep a work-in-progress comparison across page switches and popup dismissal.
        // Never serialize the challenges or replies in WidgetSettings.
        private FrameworkElement _fingerprintForm;
        private bool _formDark;
        private TextBox[] _sampleTexts, _sampleCounts;
        private Dictionary<string,object>[] _questions;

        private void BuildRouting()
        {
            NewLiveCard();
            if (_fingerprintForm != null && _formDark == PanelTheme.Dark)
            {
                _body.Children.Add(_fingerprintForm);
                return;
            }
            _formDark = PanelTheme.Dark;
            var card = new StackPanel();
            var form = _fingerprintForm = PanelTheme.Card(card);
            _body.Children.Add(form);
            card.Children.Add(PanelTheme.Row(Heading("Dubias · 模型指纹",14), PanelTheme.Pill("离线评分", PanelTheme.Green, PanelTheme.Mint)));
            card.Children.Add(Note("左侧填题目要求的个数，右侧粘贴已有数字回答。1–2 份可排名，3 份可计算库内置信度。"));
            card.Children.Add(Note("本机分析，不上传样本。可选「复制题」，自己发给模型作答才会消耗额度。", PanelTheme.Green));
            var inputs = new TextBox[3];
            var counts = new TextBox[3];
            var copy = new Button[3];
            var results = new StackPanel();
            var run = PanelTheme.Button("分析已有样本", () => {}, true);
            var clear = PanelTheme.Button("清空", () => {
                _questions = null;
                foreach (var input in inputs) { input.IsUndoEnabled = false; input.Clear(); input.IsUndoEnabled = true; }
                foreach (var count in counts) count.Text = "300";
                results.Children.Clear();
            });
            Action<bool> busy = value => {
                foreach (var field in inputs.Concat(counts)) field.IsReadOnly = value;
                foreach (var b in copy) b.IsEnabled = !value;
                run.IsEnabled = clear.IsEnabled = !value;
            };
            for (int i=0; i<3; i++)
            {
                var row = new DockPanel { Margin = new Thickness(0,8,0,0) };
                var name = Muted("样本 " + (i+1));
                name.Margin = new Thickness(0,0,6,0);
                row.Children.Add(name);
                counts[i] = Field("样本 " + (i+1) + " 要求个数",4);
                counts[i].Text = _sampleCounts == null ? "300" : _sampleCounts[i].Text;
                counts[i].Width = 44;
                counts[i].Margin = new Thickness(0,0,6,0);
                inputs[i] = Field("样本 " + (i+1) + " 数字回答",10000);
                if (_sampleTexts != null) inputs[i].Text = _sampleTexts[i].Text;
                inputs[i].AcceptsReturn = true;
                inputs[i].VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
                inputs[i].HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
                inputs[i].TextChanged += (s,e) => results.Children.Clear();
                counts[i].TextChanged += (s,e) => results.Children.Clear();
                row.Children.Add(counts[i]);
                int slot = i;
                var button = copy[i] = PanelTheme.Button("复制题", () => {});
                button.Padding = new Thickness(5, 0, 5, 0);
                button.Margin = new Thickness(5, 0, 0, 0);
                button.ToolTip = "在本机生成第 " + (i+1) + " 题并复制，不会发送请求";
                AutomationProperties.SetName(button, "复制样本 " + (i+1) + " 的题目");
                button.Click += async (sender, args) => {
                    results.Children.Clear();
                    if (!String.IsNullOrWhiteSpace(inputs[slot].Text))
                    {
                        results.Children.Add(Note("该栏已有回答，请使用空栏，或先清除这份回答。"));
                        return;
                    }
                    if (_questions == null)
                    {
                        busy(true);
                        var data = await System.Threading.Tasks.Task.Run(() => LocalInsights.QuestionsAsync());
                        if (_closed || _fingerprintForm != form) return;
                        busy(false);
                        var generated = Items(data, "questions");
                        if (generated.Length != 3)
                        {
                            results.Children.Add(Note("生成题目失败，请检查 Node.js 24 和离线库。", PanelTheme.Rose));
                            return;
                        }
                        _questions = generated;
                    }
                    if (!IsVisible || Page != PanelPage.Routing) return;
                    try
                    {
                        Clipboard.SetText(CodexUsage.GetString(_questions[slot], "prompt"));
                        counts[slot].Text = CodexUsage.GetInt(_questions[slot], "expected_count").ToString();
                        results.Children.Add(Note("已复制第 " + (slot+1) + " 题。请保留原题语言，在独立对话中取样，再粘贴回答。", PanelTheme.Green));
                    }
                    catch (System.Runtime.InteropServices.ExternalException)
                    {
                        results.Children.Add(Note("剪贴板暂时不可用，请重试。", PanelTheme.Rose));
                    }
                };
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
                row.Children.Add(inputs[i]);
                card.Children.Add(row);
            }
            _sampleTexts = inputs;
            _sampleCounts = counts;
            run.Margin = new Thickness(0,0,7,0);
            var actions = PanelTheme.Row(run, clear);
            actions.Margin = new Thickness(0,10,0,0);
            card.Children.Add(actions);
            card.Children.Add(results);
            run.Click += async (sender, args) => {
                results.Children.Clear();
                var samples = new List<object>();
                for (int i=0;i<3;i++)
                {
                    if (String.IsNullOrWhiteSpace(inputs[i].Text)) continue;
                    int count;
                    if (!Int32.TryParse(counts[i].Text, out count) || count < 80 || count > 1000)
                    {
                        results.Children.Add(Note("样本 " + (i+1) + " 的要求个数应在 80 到 1000 之间。", PanelTheme.Rose));
                        return;
                    }
                    samples.Add(new { text = inputs[i].Text, expected_count = count });
                }
                if (samples.Count == 0) { results.Children.Add(Note("请先粘贴至少一份数字样本。")); return; }
                busy(true);
                run.Content = "正在本机评分…";
                var data = await System.Threading.Tasks.Task.Run(() => LocalInsights.ReadAsync(samples));
                if (_closed || _fingerprintForm != form) return;
                busy(false);
                run.Content = "分析已有样本";
                string error = CodexUsage.GetString(data,"error");
                if (error != null)
                {
                    results.Children.Add(Note(error == "short" ? "样本太短，请检查要求个数和数字范围（1–355）。" :
                        error == "duplicate" ? "样本重复，请使用不同的回答。" :
                        error == "not_model" ? "数字规律不像模型回答，未生成排名。" :
                        error == "runtime" ? "请检查 Node.js 24 和离线库是否完整。" : "样本无法评分，请检查数字或离线库。", PanelTheme.Rose));
                    return;
                }
                results.Children.Add(PanelTheme.Rule());
                results.Children.Add(Heading("候选模型 · 前五名",13));
                int rank = 0;
                foreach (var item in Items(data,"rows"))
                {
                    var p = CodexUsage.GetNumber(item,"p");
                    string model = CodexUsage.GetString(item,"name");
                    var row = PanelTheme.Row(PanelTheme.Text(++rank + "   " + model,12,rank==1 ? PanelTheme.Purple : PanelTheme.Ink,rank==1),
                        Muted(p.HasValue ? WidgetView.Percent(100*p.Value) : "仅排名"));
                    row.ToolTip = model;
                    row.Margin = new Thickness(0,5,0,0);
                    results.Children.Add(row);
                    if (p.HasValue) results.Children.Add(PanelTheme.Progress(100*p.Value,PanelTheme.Purple));
                }
                var bank = CodexUsage.GetString(data, "bank") ?? "";
                results.Children.Add(Note("参考库 " + (bank.Length >= 10 ? bank.Substring(0,10) : bank) + " · " +
                    CodexUsage.GetInt(data, "size") + " 个候选。库外模型不参与排名，分数不能证明真实路由。"));
                if (IsVisible && Page == PanelPage.Routing) results.BringIntoView();
            };
        }

        private static TextBox Field(string label,int length)
        {
            var text = new TextBox { FontFamily = PanelTheme.Font, FontSize = 12, Height = 32, MaxLength = length,
                Padding = new Thickness(6,4,6,4), VerticalContentAlignment = VerticalAlignment.Center,
                Background = PanelTheme.Surface, Foreground = PanelTheme.Ink, BorderBrush = PanelTheme.Lavender,
                CaretBrush = PanelTheme.Purple, ToolTip = label };
            AutomationProperties.SetName(text,label);
            return text;
        }
    }
}
