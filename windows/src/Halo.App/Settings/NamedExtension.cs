using System.Globalization;
using System.Windows.Markup;
using Halo.Core;

namespace Halo.App.Settings;

/// <summary>XAML text with the app's name in it: <c>{settings:Named 'Start {0} at sign-in'}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
internal sealed class NamedExtension(string format) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => string.Format(CultureInfo.InvariantCulture, format, Host.AppName);
}
