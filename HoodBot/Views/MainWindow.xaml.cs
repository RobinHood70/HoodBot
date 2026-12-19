namespace RobinHood70.HoodBot.Views;

using System.Diagnostics.CodeAnalysis;
using System.Windows;

/// <summary>Interaction logic for MainWindow.xaml.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated via XAML")]
internal sealed partial class MainWindow : Window
{
	#region Constructors
	public MainWindow()
	{
		this.InitializeComponent();
	}
	#endregion
}