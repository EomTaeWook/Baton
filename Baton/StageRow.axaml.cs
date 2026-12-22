using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 설정의 보드 단계 화면에서 단계 하나를 고치는 줄이다.
    public partial class StageRow : UserControl
    {
        // 흰 카드와 회색 배경 위에서 서로 구분되는 색이다. 앞의 다섯 개는 기본 단계의 색이다.
        private static readonly (string Value, string Name)[] Colors =
        [
            ("#8995AB", "Color.Gray"), ("#3574D4", "Color.Blue"), ("#7054C8", "Color.Purple"), ("#D98C14", "Color.Orange"), ("#199C79", "Color.Green"),
            ("#CF3F4F", "Color.Red"), ("#D0578F", "Color.Pink"), ("#1D97B5", "Color.Cyan"), ("#7A8B22", "Color.Olive"), ("#3A4358", "Color.Black")
        ];

        private readonly string _status = string.Empty;
        private string _color = string.Empty;

        // 옮길 방향이다. 앞은 -1, 뒤는 1이다.
        internal event Action<StageRow, int> Moved;

        internal string[] Values => new BoardStage { Status = _status, Name = StageName.Text ?? string.Empty, Color = _color, IsHidden = Shown.IsChecked != true }.Values;

        public StageRow()
        {
            InitializeComponent();
        }

        internal StageRow(BoardStage stage) : this()
        {
            _status = stage.Status;
            var defaultName = BoardStages.Default.NameOf(stage.Status);
            DefaultName.Text = defaultName;
            StageName.MaxLength = BoardStages.NameLength;
            StageName.PlaceholderText = defaultName;
            StageName.Text = stage.Name;
            Shown.IsChecked = stage.IsHidden == false;
            Describe(ColorButton, "Stage.ColorLabel", defaultName);
            Describe(Shown, "Stage.ShownLabel", defaultName);
            Describe(ForwardButton, "Stage.MoveForward", defaultName);
            Describe(BackButton, "Stage.MoveBack", defaultName);
            AutomationProperties.SetName(StageName, StringHelper.Format("Stage.NameLabel", defaultName));
            FillPalette();
            ShowColor(stage.Color);
        }

        // 맨 앞과 맨 뒤에서는 그 방향으로 더 옮길 수 없다.
        internal void AllowMoves(bool canMoveForward, bool canMoveBack)
        {
            ForwardButton.IsEnabled = canMoveForward;
            BackButton.IsEnabled = canMoveBack;
        }

        private static void Describe(Control control, string name, string stageName)
        {
            var text = StringHelper.Format(name, stageName);
            AutomationProperties.SetName(control, text);
            ToolTip.SetTip(control, text);
        }

        private void FillPalette()
        {
            foreach (var (value, name) in Colors)
            {
                Button choice = new() { Classes = { "mode" }, Width = 38, Height = 38, Padding = new(0) };
                choice.Content = new Border { Background = Brush.Parse(value), Width = 20, Height = 20, CornerRadius = new(10) };
                AutomationProperties.SetName(choice, StringHelper.GetString(name));
                ToolTip.SetTip(choice, StringHelper.GetString(name));
                choice.Click += (_, _) =>
                {
                    ShowColor(value);
                    ColorButton.Flyout.Hide();
                };
                Palette.Children.Add(choice);
            }
        }

        private void ShowColor(string color)
        {
            _color = color;
            Swatch.Background = Brush.Parse(color);
        }

        private void MoveForward(object sender, RoutedEventArgs arguments)
        {
            Moved?.Invoke(this, -1);
        }

        private void MoveBack(object sender, RoutedEventArgs arguments)
        {
            Moved?.Invoke(this, 1);
        }
    }
}
