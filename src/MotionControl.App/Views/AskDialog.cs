using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MotionControl.App.Views;

/// <summary>One question, two plainly worded answers.</summary>
public sealed class AskDialog : Window
{
    public AskDialog(string title, string detail, string yes, string no)
    {
        Title = title;
        SizeToContent = SizeToContent.Height;
        Width = 440;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontSize = 17;
        SetResourceReference(BackgroundProperty, "PanelBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        SetResourceReference(FontFamilyProperty, "TextFont");

        var ok = Ui.Button(yes, () => DialogResult = true, "SolidButton");
        var cancel = Ui.Button(no, () => DialogResult = false);
        cancel.IsCancel = true;
        cancel.IsDefault = true;
        var body = new StackPanel { Margin = new Thickness(28, 22, 28, 20) };
        var head = Ui.Text(title, "PageTitle");
        head.Margin = new Thickness(0, 0, 0, 6);
        body.Children.Add(head);
        body.Children.Add(Ui.Text(detail, "Note", 17));
        body.Children.Add(new WrapPanel { Margin = new Thickness(0, 20, 0, 0), Children = { ok, cancel } });
        Content = body;
        Loaded += (_, _) => Keyboard.Focus(cancel);
    }

    public static bool Ask(Window owner, string title, string detail, string yes, string no) =>
        new AskDialog(title, detail, yes, no) { Owner = owner }.ShowDialog() == true;
}
