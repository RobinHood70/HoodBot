namespace RobinHood70.HoodBot.ViewModels;

using System.Diagnostics.CodeAnalysis;

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated via XAML")]
internal sealed class SettingsParameters(WikiInfoViewModel selectedItem)
{
	#region Public Properties
	public WikiInfoViewModel SelectedItem { get; } = selectedItem;
	#endregion
}