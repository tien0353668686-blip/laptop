using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Falco.App.Services;

namespace Falco.App.Views;

public partial class DiskIntelligenceWindow : Window
{
    private readonly ObservableCollection<DiskScanItem> _items = new();
    private CancellationTokenSource? _scanCts;

    public DiskIntelligenceWindow()
    {
        InitializeComponent();
        ResultsGrid.ItemsSource = _items;
    }

    private async void OnScan(object sender, RoutedEventArgs e)
    {
        if (_scanCts != null) return;
        _scanCts = new CancellationTokenSource();
        BtnScan.IsEnabled = false; BtnCancel.IsEnabled = true; ScanProgress.Visibility = Visibility.Visible;
        ScanProgress.IsIndeterminate = true; TxtStatus.Text = "Đang quét. Quá trình có thể mất vài phút...";
        _items.Clear();
        var progress = new Progress<string>(s => TxtStatus.Text = s);
        try
        {
            var report = await DiskIntelligenceService.ScanAsync(progress, _scanCts.Token);
            foreach (var item in report.Items) _items.Add(item);
            TxtTotal.Text = DiskIntelligenceService.Format(report.TotalBytes);
            TxtUsed.Text = DiskIntelligenceService.Format(report.UsedBytes);
            TxtFree.Text = DiskIntelligenceService.Format(report.FreeBytes);
            UpdateSelectedEstimate();
            TxtStatus.Text = $"Đã phân tích {_items.Count} mục. Chọn từng mục để xem đề xuất.";
        }
        catch (OperationCanceledException) { TxtStatus.Text = "Đã hủy quét."; }
        catch (Exception ex) { TxtStatus.Text = "Lỗi quét: " + ex.Message; }
        finally
        {
            _scanCts.Dispose(); _scanCts=null; BtnScan.IsEnabled=true; BtnCancel.IsEnabled=false;
            ScanProgress.IsIndeterminate=false; ScanProgress.Visibility=Visibility.Collapsed;
        }
    }

    private void OnCancel(object sender, RoutedEventArgs e) => _scanCts?.Cancel();

    private void OnGridChanged(object? sender, EventArgs e) => UpdateSelectedEstimate();

    private void OnSelectSafe(object sender, RoutedEventArgs e)
    {
        foreach (var item in _items) item.Selected = item.CanDelete && item.Bytes > 0;
        ResultsGrid.Items.Refresh(); UpdateSelectedEstimate();
    }

    private void OnOpenLocation(object sender, RoutedEventArgs e)
    {
        if (ResultsGrid.SelectedItem is not DiskScanItem item) { MessageBox.Show(this,"Hãy chọn một dòng trước.","HP PC MASTER"); return; }
        try
        {
            if (File.Exists(item.Path)) Process.Start("explorer.exe", $"/select,\"{item.Path}\"");
            else if (Directory.Exists(item.Path)) Process.Start("explorer.exe", $"\"{item.Path}\"");
            else MessageBox.Show(this,"Đường dẫn không còn tồn tại.","HP PC MASTER");
        }
        catch (Exception ex) { MessageBox.Show(this,ex.Message,"Không mở được vị trí"); }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        ResultsGrid.CommitEdit(); ResultsGrid.CommitEdit();
        var selected = _items.Where(x=>x.Selected && x.CanDelete && x.Bytes>0).ToList();
        if (selected.Count==0) { MessageBox.Show(this,"Chưa có mục an toàn nào được chọn.","HP PC MASTER"); return; }
        long estimate=selected.Sum(x=>x.Bytes);
        var names=string.Join("\n",selected.Take(12).Select(x=>$"• {x.Name} ({x.SizeText})"));
        if(selected.Count>12) names += $"\n... và {selected.Count-12} mục khác";
        var confirm=MessageBox.Show(this,
            $"Bạn sắp chuyển dữ liệu đã chọn vào Thùng rác.\nDung lượng ước tính: {DiskIntelligenceService.Format(estimate)}\n\n{names}\n\nTiếp tục?",
            "Xác nhận dọn dẹp ổ C",MessageBoxButton.YesNo,MessageBoxImage.Warning);
        if(confirm!=MessageBoxResult.Yes) return;
        var result=DiskIntelligenceService.DeleteSelected(selected);
        TxtStatus.Text=$"Đã xử lý {result.deleted} mục; bỏ qua {result.skipped} mục. Hãy quét lại để xác nhận dung lượng.";
        MessageBox.Show(this,$"Đã chuyển vào Thùng rác: {result.deleted} mục.\nBỏ qua/không xóa được: {result.skipped} mục.\nDung lượng ước tính của các nhóm: {DiskIntelligenceService.Format(result.freedEstimate)}\n\nLưu ý: dung lượng thực tế chỉ xác nhận sau khi quét lại và có thể chưa tăng cho đến khi làm trống Thùng rác.",
            "Kết quả dọn dẹp",MessageBoxButton.OK,MessageBoxImage.Information);
        _ = RefreshAfterDelete();
    }

    private async Task RefreshAfterDelete()
    {
        await Task.Delay(700);
        if(IsVisible) OnScan(this,new RoutedEventArgs());
    }

    private void UpdateSelectedEstimate()
    {
        long bytes=_items.Where(x=>x.Selected && x.CanDelete).Sum(x=>x.Bytes);
        TxtClean.Text=DiskIntelligenceService.Format(bytes);
    }
}
