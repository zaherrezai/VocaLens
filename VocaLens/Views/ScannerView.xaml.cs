namespace VocaLens.Views;
using VocaLens.ViewModels;
public partial class ScannerView : ContentPage
{
	public ScannerView()
	{
		InitializeComponent();
		BindingContext = new ScannerViewModel();
	}
}