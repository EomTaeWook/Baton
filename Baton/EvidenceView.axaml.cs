using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Baton.Localization;

namespace Baton
{
    public partial class EvidenceView : UserControl
    {
        private static readonly FilePickerFileType CaptureType = new(StringHelper.GetString("Evidence.FileType"))
        {
            Patterns = ["*.png", "*.jpg", "*.jpeg"]
        };

        private List<string> _files;
        private int _index;
        private ImageWindow _viewer;

        public EvidenceView()
        {
            InitializeComponent();
        }

        internal void ShowFiles(string label, List<string> files, bool editable)
        {
            _viewer?.Close();
            Heading.Text = label;
            _files = files;
            _index = 0;
            EditActions.IsVisible = editable;
            RefreshPreview();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs arguments)
        {
            base.OnAttachedToVisualTree(arguments);
            if (_files != null)
            {
                RefreshPreview();
            }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs arguments)
        {
            _viewer?.Close();
            SetPreview(null, string.Empty);
            base.OnDetachedFromVisualTree(arguments);
        }

        private void ViewSizeChanged(object sender, SizeChangedEventArgs arguments)
        {
            if (_files != null)
            {
                UpdateHeader();
            }
        }

        private void UpdateHeader()
        {
            Navigation.IsVisible = _files.Count > 0;
            PreviousButton.IsVisible = _files.Count > 1;
            NextButton.IsVisible = _files.Count > 1;
            PreviousButton.IsEnabled = _index > 0;
            NextButton.IsEnabled = _index + 1 < _files.Count;
            RemoveButton.IsEnabled = _files.Count > 0;
            ExpandButton.IsVisible = _files.Count > 0;
            if (_files.Count == 0)
            {
                PageNumber.Text = string.Empty;
                return;
            }
            var availableWidth = Bounds.Width;
            if (EditActions.IsVisible)
            {
                availableWidth -= 98;
            }
            if (availableWidth < 280)
            {
                PageNumber.Text = $"{_index + 1}/{_files.Count}";
                ExpandButton.Content = StringHelper.GetString("Evidence.ExpandShort");
                return;
            }
            PageNumber.Text = $"{_index + 1} / {_files.Count}";
            ExpandButton.Content = StringHelper.GetString("Evidence.Expand");
        }

        private void RefreshPreview()
        {
            UpdateHeader();
            Notice.IsVisible = false;
            if (_files.Count == 0)
            {
                ToolTip.SetTip(Heading, null);
                SetPreview(null, StringHelper.GetString("Evidence.Empty"));
                return;
            }
            if (TopLevel.GetTopLevel(this) == null)
            {
                SetPreview(null, string.Empty);
                return;
            }

            var path = _files[_index];
            var fileName = Path.GetFileName(path);
            ToolTip.SetTip(Heading, fileName);
            if (File.Exists(path) == false)
            {
                SetPreview(null, $"{StringHelper.GetString("Evidence.FileMissing")}\n{fileName}");
                return;
            }
            var bitmap = ReadCapture(path);
            if (bitmap == null)
            {
                SetPreview(null, $"{StringHelper.GetString("Evidence.Unreadable")}\n{fileName}");
                return;
            }
            SetPreview(bitmap, string.Empty);
        }

        private void SetPreview(Bitmap bitmap, string message)
        {
            // 확대 창과 본문이 같은 원본을 쓴다. 양쪽에서 교체한 뒤 이전 이미지를 해제한다.
            var previous = Preview.Source as Bitmap;
            Preview.Source = bitmap;
            PreviewButton.IsVisible = bitmap != null;
            ExpandButton.IsEnabled = bitmap != null;
            Placeholder.Text = message;
            Placeholder.IsVisible = bitmap == null;
            if (_viewer is { IsVisible: true })
            {
                _viewer.ShowCapture(bitmap, message, _index, _files.Count, Path.GetFileName(_files[_index]));
            }
            previous?.Dispose();
        }

        private static Bitmap ReadCapture(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }
            if (CaptureType.Patterns.Contains("*" + Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) == false)
            {
                return null;
            }
            try
            {
                return new Bitmap(path);
            }
            catch (Exception)
            {
                // 손상된 이미지도 기존 티켓에서는 넘기거나 목록에서 제외할 수 있어야 한다.
                return null;
            }
        }

        private void PreviousClicked(object sender, RoutedEventArgs arguments)
        {
            MoveCapture(-1);
        }

        private void NextClicked(object sender, RoutedEventArgs arguments)
        {
            MoveCapture(1);
        }

        private void MoveCapture(int step)
        {
            var index = _index + step;
            if (index < 0)
            {
                return;
            }
            if (index >= _files.Count)
            {
                return;
            }
            _index = index;
            RefreshPreview();
        }

        private async void AddClicked(object sender, RoutedEventArgs arguments)
        {
            if (EditActions.IsVisible == false)
            {
                return;
            }
            var owner = TopLevel.GetTopLevel(this);
            if (owner == null)
            {
                return;
            }
            var files = _files;
            IReadOnlyList<IStorageFile> selectedFiles;
            try
            {
                selectedFiles = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = StringHelper.Format("Evidence.AddTitle", Heading.Text),
                    AllowMultiple = true,
                    FileTypeFilter = [CaptureType]
                });
            }
            catch (Exception)
            {
                Notice.Text = StringHelper.GetString("Evidence.PickerFailed");
                Notice.IsVisible = true;
                return;
            }
            if (selectedFiles.Count == 0)
            {
                return;
            }

            var invalidCount = 0;
            var firstAddedIndex = files.Count;
            foreach (var file in selectedFiles)
            {
                string path;
                using (file)
                {
                    path = file.TryGetLocalPath();
                }
                if (files != _files)
                {
                    continue;
                }
                if (EditActions.IsVisible == false)
                {
                    continue;
                }
                if (files.Contains(path, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }
                using var bitmap = ReadCapture(path);
                if (bitmap == null)
                {
                    invalidCount++;
                    continue;
                }
                files.Add(path);
            }
            if (files != _files)
            {
                return;
            }
            if (files.Count > firstAddedIndex)
            {
                _index = firstAddedIndex;
                RefreshPreview();
            }
            else
            {
                Notice.Text = StringHelper.GetString("Evidence.AlreadyAdded");
                Notice.IsVisible = true;
            }
            if (invalidCount > 0)
            {
                Notice.Text = StringHelper.Format("Evidence.Invalid", invalidCount);
                Notice.IsVisible = true;
            }
        }

        private void RemoveClicked(object sender, RoutedEventArgs arguments)
        {
            if (EditActions.IsVisible == false)
            {
                return;
            }
            if (_files.Count == 0)
            {
                return;
            }
            _files.RemoveAt(_index);
            _index = Math.Max(0, Math.Min(_index, _files.Count - 1));
            RefreshPreview();
        }

        private async void PreviewClicked(object sender, RoutedEventArgs arguments)
        {
            if (_viewer != null)
            {
                return;
            }
            if (Preview.Source is not Bitmap bitmap)
            {
                return;
            }
            if (TopLevel.GetTopLevel(this) is not Window owner)
            {
                return;
            }
            _viewer = new ImageWindow(Heading.Text, MoveCapture);
            try
            {
                _viewer.ShowCapture(bitmap, string.Empty, _index, _files.Count, Path.GetFileName(_files[_index]));
                await _viewer.ShowDialog(owner);
            }
            finally
            {
                _viewer = null;
            }
        }
    }
}
