using System.Windows;
using System.Windows.Controls;

namespace DeskPanel.Ui;

internal sealed class SourceEditor : DialogShell
{
    public CustomSource Result { get; private set; }
    public SourceEditor(CustomSource source) : base(source == null ? "新增额度接口" : "编辑额度接口",
        560, Math.Min(690, SystemParameters.WorkArea.Height - 28))
    {
        source ??= new CustomSource();
        var form = new StackPanel();
        TextBox Input(string title, string value, string example, bool multiline = false)
        {
            var box = Kit.Input(value, multiline);
            box.ToolTip = example;
            var field = Kit.Field(box);
            field.Width = 320;
            if (multiline)
            {
                box.Height = 76;
                box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            }
            form.Children.Add(Widgets.Row(title, null, field, false));
            return box;
        }
        var name = Input("名称", source.Name, "供应商名称");
        name.MaxLength = 20;
        var url = Input("接口地址", source.Url, "https://api.example.com/balance");
        var method = new Widgets.Segmented(source.Method, ("GET", "GET"), ("POST", "POST"));
        form.Children.Add(Widgets.Row("请求方式", null, method, false));
        var body = Input("JSON 请求体", source.Body, "{}", true);
        var bodyRow = form.Children[form.Children.Count - 1];
        void ToggleBody() => bodyRow.Visibility = method.Value == "POST" ? Visibility.Visible : Visibility.Collapsed;
        method.Changed += _ => ToggleBody();
        ToggleBody();
        var header = Input("鉴权请求头", source.Header, "Authorization 或 X-API-Key");
        var (host, secret) = Kit.Secret(source.Token);
        // 接口迁移到另一台服务器时，不自动复用原站的凭据。
        if (!string.IsNullOrEmpty(source.Token))
        {
            var original = Uri.TryCreate(source.Url, UriKind.Absolute, out var oldUrl) ? oldUrl : null;
            bool untouched = true;
            secret.PasswordChanged += (_, _) => untouched = false;
            url.TextChanged += (_, _) =>
            {
                if (untouched && (!Uri.TryCreate(url.Text.Trim(), UriKind.Absolute, out var next)
                    || next.Authority != original?.Authority || next.Scheme != original.Scheme))
                    secret.Clear();
            };
        }
        host.ToolTip = "Authorization 默认使用 Bearer，其他请求头直接发送密钥";
        form.Children.Add(Widgets.Row("密钥（可选）", null, host, false));
        var path = Input("数值路径", source.ValuePath, "data.balance 或 data.items[0].used");
        var kind = new Widgets.Segmented(source.Used ? "used" : "left", ("left", "剩余"), ("used", "已用"));
        form.Children.Add(Widgets.Row("数值含义", null, kind, false));
        var total = Input("总额或路径（可选）", source.Total, "100 或 data.total");
        var unit = Input("单位（可选）", source.Unit, "元、USD、次、%");
        unit.MaxLength = 12;
        var status = Kit.Label("");
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.VerticalAlignment = VerticalAlignment.Center;
        CustomSource Read() => new()
        {
            Id = source.Id, Name = name.Text.Trim(), Url = url.Text.Trim(), Method = method.Value,
            Header = header.Text.Trim(), Token = secret.Password.Trim(), Body = body.Text,
            ValuePath = path.Text.Trim(), Used = kind.Value == "used", Total = total.Text.Trim(), Unit = unit.Text.Trim()
        };
        CancellationTokenSource pending = null;
        Closed += (_, _) => pending?.Cancel();
        var test = Kit.Button("测试", false, async () =>
        {
            if (pending != null) return;
            var item = Read();
            status.Text = "测试中";
            using var cts = new CancellationTokenSource();
            pending = cts;
            var reading = await item.FetchAsync(cts.Token);
            pending = null;
            if (!cts.IsCancellationRequested) status.Text = reading.Error ?? reading.Text;
        });
        var save = Kit.Button("确定", true, () =>
        {
            var item = Read();
            if (item.Validate() is string error) { status.Text = error; return; }
            Result = item;
            DialogResult = true;
        });
        save.Margin = new Thickness(10,0,0,0);
        var footer = new DockPanel { Margin = new Thickness(0,12,0,0) };
        DockPanel.SetDock(save, Dock.Right);
        DockPanel.SetDock(test, Dock.Right);
        footer.Children.Add(save);
        footer.Children.Add(test);
        footer.Children.Add(status);
        Body.RowDefinitions.Add(new RowDefinition());
        Body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(footer,1);
        Body.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Body.Children.Add(footer);
    }
}
