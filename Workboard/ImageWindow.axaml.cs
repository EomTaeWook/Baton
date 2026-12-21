using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using System;

namespace Workboard
{
    public partial class ImageWindow : Window
    {
        private readonly Action<int> _moveCapture;

        public ImageWindow()
        {
            InitializeComponent();
            AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);
        }

        internal ImageWindow(string label, Action<int> moveCapture) : this()
        {
            Description.Text = label;
            _moveCapture = moveCapture;
        }

        internal void ShowCapture(Bitmap bitmap, string message, int index, int count, string fileName)
        {
            PageNumber.Text = $"{index + 1} / {count}";
            Title = $"{Description.Text} · {PageNumber.Text}";
            ToolTip.SetTip(Description, fileName);
            PreviousButton.IsVisible = count > 1;
            NextButton.IsVisible = count > 1;
            PreviousButton.IsEnabled = index > 0;
            NextButton.IsEnabled = index + 1 < count;
            Placeholder.Text = message;
            Placeholder.IsVisible = bitmap == null;
            Capture.Source = bitmap;
        }

        protected override void OnClosed(EventArgs arguments)
        {
            Capture.Source = null;
            base.OnClosed(arguments);
        }

        private void HandleKey(object sender, KeyEventArgs arguments)
        {
            switch (arguments.Key)
            {
                case Key.Left:
                    arguments.Handled = true;
                    _moveCapture(-1);
                    break;
                case Key.Right:
                    arguments.Handled = true;
                    _moveCapture(1);
                    break;
                case Key.Escape:
                    arguments.Handled = true;
                    Close();
                    break;
            }
        }

        private void PreviousClicked(object sender, RoutedEventArgs arguments)
        {
            _moveCapture(-1);
        }

        private void NextClicked(object sender, RoutedEventArgs arguments)
        {
            _moveCapture(1);
        }

        private void CloseClicked(object sender, RoutedEventArgs arguments)
        {
            Close();
        }
    }
}
