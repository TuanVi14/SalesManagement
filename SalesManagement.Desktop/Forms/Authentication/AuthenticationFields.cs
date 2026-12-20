namespace SalesManagement.Desktop.Forms.Authentication;

internal static class AuthenticationFields
{
    public static TableLayoutPanel CreateLayout() => new()
    {
        AutoSize = true,
        ColumnCount = 1,
        Dock = DockStyle.Top,
        Padding = new Padding(20)
    };

    public static TextBox PasswordBox(string name, string caption) => new()
    {
        Name = name, AccessibleName = caption, UseSystemPasswordChar = true, MaxLength = 256
    };

    public static void AddField(TableLayoutPanel panel, string caption, TextBox textBox)
    {
        panel.Controls.Add(new Label { Text = caption, AutoSize = true });
        textBox.Dock = DockStyle.Fill;
        textBox.Margin = new Padding(3, 3, 3, 9);
        panel.Controls.Add(textBox);
    }

    public static FlowLayoutPanel CreateActions(params Button[] buttons)
    {
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true };
        actions.Controls.AddRange(buttons);
        return actions;
    }
}
