namespace RAWSelectionAssistant.Views;

public partial class CaptureReviewView : System.Windows.Controls.UserControl
{
    public CaptureReviewView() => InitializeComponent();
    private void Photos_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if(sender is System.Windows.Controls.ListBox list && DataContext is ViewModels.CaptureReviewViewModel vm)
            vm.SetSelectedPhotos(list.SelectedItems.OfType<ViewModels.ReviewItem>().ToArray());
    }
}
