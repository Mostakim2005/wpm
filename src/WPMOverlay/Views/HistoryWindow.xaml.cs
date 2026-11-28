using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using WpfMessageBox = System.Windows.MessageBox;
using WpfSaveFileDialog = Microsoft.Win32.SaveFileDialog;
using WPMOverlay.Models;
using WPMOverlay.Services;

namespace WPMOverlay.Views
{
    public partial class HistoryWindow : Window
    {
        private readonly DatabaseService _databaseService;
        private readonly TypingEngine? _typingEngine;
        private List<TypingSession> _loadedSessions = new();
        private int _currentLimit = 250;
        private bool _isBusy;
        private bool _isInitialized;

        public HistoryWindow(DatabaseService databaseService, TypingEngine? typingEngine = null)
        {
            InitializeComponent();
            _databaseService = databaseService;
            _typingEngine = typingEngine;
            _isInitialized = true;

            Loaded += HistoryWindow_Loaded;
        }

        private async void HistoryWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDataAsync();
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            Cursor = busy ? System.Windows.Input.Cursors.Wait : null;
            BtnBackupDb.IsEnabled = !busy;
            BtnExportCsv.IsEnabled = !busy;
            BtnRefresh.IsEnabled = !busy;
            BtnDeleteSelected.IsEnabled = !busy;
            BtnClearHistory.IsEnabled = !busy;
            BtnLoadMore.IsEnabled = !busy;
        }

        private DateTime? GetSelectedDateCutoffUtc()
        {
            if (CmbDateFilter.SelectedItem is ComboBoxItem item && item.Tag is string tag)
            {
                return tag switch
                {
                    "Today" => DateTime.Today.ToUniversalTime(),
                    "7d" => DateTime.UtcNow.AddDays(-7),
                    "30d" => DateTime.UtcNow.AddDays(-30),
                    _ => null
                };
            }
            return null;
        }

        private double? GetMinAvgWpmFilter()
        {
            if (double.TryParse(TxtMinWpmFilter.Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double minWpm) && minWpm > 0)
            {
                return minWpm;
            }
            return null;
        }

        private async Task LoadDataAsync()
        {
            if (_isBusy) return;
            SetBusy(true);
            try
            {
                DateTime? cutoffUtc = GetSelectedDateCutoffUtc();
                double? minWpm = GetMinAvgWpmFilter();
                int limit = _currentLimit;

                var (summary, sessions) = await Task.Run(() =>
                {
                    var stats = _databaseService.GetStatsSummary();
                    var recent = _databaseService.GetRecentSessions(limit: limit, offset: 0, startedAfterUtc: cutoffUtc, minAvgWpm: minWpm);
                    return (stats, recent);
                });

                _loadedSessions = sessions;

                TxtAllTimeTop.Text = $"{summary.AllTimeTopWpm:F0} WPM";
                TxtTodayTop.Text = $"{summary.TodayTopWpm:F0} WPM";
                TxtLifetimeAvg.Text = $"{summary.OverallAvgWpm:F0} WPM";
                TxtTotalWords.Text = $"{summary.TotalWordsTyped:N0}";
                TxtTotalSessions.Text = $"{summary.TotalSessions:N0}";

                BtnLoadMore.Visibility = sessions.Count >= limit ? Visibility.Visible : Visibility.Collapsed;
                ApplySearchFilter();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("HistoryWindow.LoadDataAsync", ex);
                WpfMessageBox.Show($"Failed to load typing history: {ex.Message}", "Load Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void ApplySearchFilter()
        {
            string query = TxtSearchFilter.Text?.Trim() ?? string.Empty;
            List<TypingSession> filtered;

            if (string.IsNullOrEmpty(query))
            {
                filtered = _loadedSessions;
            }
            else
            {
                filtered = _loadedSessions.Where(s =>
                    s.FormattedDate.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    s.FormattedAvgWpm.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    s.FormattedPeakWpm.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    s.FormattedDuration.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            GridSessions.ItemsSource = filtered;
            EmptyStatePanel.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            TxtEmptyReason.Text = _loadedSessions.Count == 0
                ? "Type anywhere in Windows for at least 1.5 seconds to record your first session (or widen your filters)."
                : "No loaded sessions match your search text.";
        }

        private async void FilterControl_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitialized || !IsLoaded) return;
            _currentLimit = 250;
            await LoadDataAsync();
        }

        private async void FilterText_Changed(object sender, TextChangedEventArgs e)
        {
            if (!_isInitialized) return;

            TxtMinWpmPlaceholder.Visibility = string.IsNullOrEmpty(TxtMinWpmFilter.Text) ? Visibility.Visible : Visibility.Collapsed;
            TxtSearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtSearchFilter.Text) ? Visibility.Visible : Visibility.Collapsed;

            if (ReferenceEquals(sender, TxtSearchFilter))
            {
                ApplySearchFilter();
            }
            else if (IsLoaded)
            {
                await LoadDataAsync();
            }
        }

        private async void ClearFilters_Click(object sender, RoutedEventArgs e)
        {
            _isInitialized = false;
            CmbDateFilter.SelectedIndex = 0;
            TxtMinWpmFilter.Text = string.Empty;
            TxtSearchFilter.Text = string.Empty;
            TxtMinWpmPlaceholder.Visibility = Visibility.Visible;
            TxtSearchPlaceholder.Visibility = Visibility.Visible;
            _currentLimit = 250;
            _isInitialized = true;
            await LoadDataAsync();
        }

        private async void LoadMore_Click(object sender, RoutedEventArgs e)
        {
            _currentLimit += 250;
            await LoadDataAsync();
        }

        private async void BackupDb_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            var sfd = new WpfSaveFileDialog
            {
                Filter = "SQLite Database (*.db)|*.db",
                FileName = $"typing_history_backup_{DateTime.Now:yyyyMMdd_HHmm}.db"
            };

            if (sfd.ShowDialog() == true)
            {
                SetBusy(true);
                try
                {
                    await Task.Run(() => _databaseService.BackupDatabase(sfd.FileName));
                    WpfMessageBox.Show("SQLite database backup saved cleanly.", "Backup Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    WpfMessageBox.Show($"Failed to back up database: {ex.Message}", "Backup Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    SetBusy(false);
                }
            }
        }

        private async void ExportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            var sfd = new WpfSaveFileDialog
            {
                Filter = "CSV Files (*.csv)|*.csv",
                FileName = $"WPM_History_{DateTime.Now:yyyyMMdd_HHmm}.csv"
            };

            if (sfd.ShowDialog() == true)
            {
                SetBusy(true);
                try
                {
                    await Task.Run(() => _databaseService.ExportToCsv(sfd.FileName));
                    WpfMessageBox.Show("Typing history exported successfully!", "Export Completed", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    WpfMessageBox.Show($"Failed to export CSV: {ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                finally
                {
                    SetBusy(false);
                }
            }
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            await LoadDataAsync();
        }

        private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            var selectedItems = GridSessions.SelectedItems.OfType<TypingSession>().ToList();

            if (selectedItems.Count == 0)
            {
                WpfMessageBox.Show(
                    "Please select one or more sessions from the table to delete.",
                    "No Entry Selected",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            string confirmPrompt;
            if (selectedItems.Count == 1)
            {
                var s = selectedItems[0];
                confirmPrompt = $"Are you sure you want to permanently delete this typing session?\n\n" +
                                $"• Date: {s.FormattedDate}\n" +
                                $"• Speed: {s.FormattedAvgWpm} (Peak: {s.FormattedPeakWpm})\n" +
                                $"• Duration: {s.FormattedDuration}\n" +
                                $"• Net Words: {s.NetWords:F1}\n\n" +
                                $"This action cannot be undone and will immediately recalculate your Top and Average metrics.";
            }
            else
            {
                confirmPrompt = $"Are you sure you want to permanently delete the {selectedItems.Count} selected typing sessions?\n\n" +
                                $"This action cannot be undone and will immediately recalculate your Top and Average metrics.";
            }

            var result = WpfMessageBox.Show(
                confirmPrompt,
                "Confirm Permanent Deletion",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                var ids = selectedItems.Select(s => s.Id).ToList();
                int deleted = 0;

                SetBusy(true);
                try
                {
                    deleted = await Task.Run(() =>
                    {
                        int count = _databaseService.DeleteSessions(ids);
                        _typingEngine?.RefreshStatsSummary(forceSyncLastSession: true);
                        return count;
                    });
                }
                catch (Exception ex)
                {
                    WpfMessageBox.Show($"Failed to delete session(s): {ex.Message}", "Delete Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                finally
                {
                    SetBusy(false);
                }

                await LoadDataAsync();

                WpfMessageBox.Show(
                    $"{deleted} session record{(deleted == 1 ? "" : "s")} removed successfully. Metrics updated.",
                    "Deletion Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        private void GridSessions_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Delete)
            {
                DeleteSelected_Click(sender, e);
                e.Handled = true;
            }
        }

        private async void ClearHistory_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;

            var result = WpfMessageBox.Show(
                "Are you sure you want to clear ALL typing history? This cannot be undone.",
                "Confirm Clear All History",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (result == MessageBoxResult.Yes)
            {
                SetBusy(true);
                try
                {
                    await Task.Run(() =>
                    {
                        _databaseService.ClearHistory();
                        _typingEngine?.RefreshStatsSummary(forceSyncLastSession: true);
                    });
                }
                catch (Exception ex)
                {
                    WpfMessageBox.Show($"Failed to clear history: {ex.Message}", "Clear History Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
                finally
                {
                    SetBusy(false);
                }

                await LoadDataAsync();
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
