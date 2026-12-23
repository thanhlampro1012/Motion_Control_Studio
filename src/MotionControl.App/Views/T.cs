using System.Windows.Markup;
using MotionControl.Core.Services;

namespace MotionControl.App.Views;

/// <summary>{v:T 'Tiếng Việt', 'English'}: picks the user's language when the page is built.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class T(string vi, string en) : MarkupExtension
{
    [ConstructorArgument("vi")] public string Vi { get; set; } = vi;
    [ConstructorArgument("en")] public string En { get; set; } = en;
    public override object ProvideValue(IServiceProvider serviceProvider) => Say.It(Vi, En);
}
