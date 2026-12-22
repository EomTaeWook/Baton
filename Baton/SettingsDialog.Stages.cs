using Avalonia.Interactivity;
using Baton.Core;
using Baton.Localization;

namespace Baton
{
    // 보드 단계의 이름, 색, 순서, 표시 여부를 바꾼다. 보드의 DB에 저장하므로 같은 보드를 쓰는 모두에게 적용된다.
    public partial class SettingsDialog
    {
        // 보드에 표시하던 단계다. 저장할 때 그사이 다른 곳에서 바꿨는지 비교한다.
        private BoardStages _stages;

        // 저장을 요청했다. 결과를 확인하지 못했어도 저장됐을 수 있으므로 창을 닫은 뒤 보드를 다시 읽는다.
        internal bool StagesChanged { get; private set; }

        // 보드를 읽지 못했으면 단계도 알 수 없으므로 바꾸지 못하게 한다.
        private void OpenStages(BoardStages stages)
        {
            _stages = stages;
            StageTab.IsEnabled = stages != null;
            if (stages != null)
            {
                ShowStages(stages);
            }
        }

        private void ShowStages(BoardStages stages)
        {
            StageNotice.Text = string.Empty;
            StageRows.Children.Clear();
            foreach (var stage in stages.Items)
            {
                StageRow row = new(stage);
                row.Moved += MoveStage;
                StageRows.Children.Add(row);
            }
            AllowMoves();
        }

        private void MoveStage(StageRow row, int offset)
        {
            var index = StageRows.Children.IndexOf(row);
            StageRows.Children.Move(index, index + offset);
            AllowMoves();
        }

        private void AllowMoves()
        {
            var last = StageRows.Children.Count - 1;
            for (var index = 0; index <= last; index++)
            {
                ((StageRow)StageRows.Children[index]).AllowMoves(index > 0, index < last);
            }
        }

        // 저장을 눌러야 적용된다.
        private void ResetStages(object sender, RoutedEventArgs arguments)
        {
            ShowStages(BoardStages.Default);
        }

        // 상태 필터에서 전체 보기와 단계를 구분할 수 있어야 한다.
        private static void RejectFilterName(BoardStages stages)
        {
            var allStages = StringHelper.GetString("Filter.AllStages");
            if (stages.Items.Any(stage => string.Equals(stage.Name, allStages, StringComparison.OrdinalIgnoreCase)) == true)
            {
                throw new FormatException(StringHelper.Format("Stage.ReservedName", allStages));
            }
        }

        private async void SaveStages(object sender, RoutedEventArgs arguments)
        {
            if (_busy == true)
            {
                return;
            }
            SetBusy(true);
            StageNotice.Text = string.Empty;
            try
            {
                var stages = BoardStages.Read(StageRows.Children.OfType<StageRow>().SelectMany(row => row.Values).ToArray());
                RejectFilterName(stages);
                StagesChanged = true;
                await _current.RunAsync(() => _current.SaveStages(stages, _stages));
            }
            catch (Exception exception)
            {
                StageNotice.Text = exception.Message;
                return;
            }
            finally
            {
                SetBusy(false);
            }
            Close();
        }
    }
}
