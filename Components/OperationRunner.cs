using CMCore.Mobile.Services;

namespace CMCore.Mobile.Components;

public sealed class OperationRunner
{
    public bool IsBusy { get; private set; }

    public async Task RunAsync(VisualElement controls, Label feedback, Func<Task<string>> action)
    {
        if (IsBusy) return;

        IsBusy = true;
        controls.IsEnabled = false;

        feedback.Text = "Working...";
        feedback.TextColor = StatusColors.Neutral;

        try
        {
            feedback.Text = await action();
            feedback.TextColor = StatusColors.Success;
        }
        catch (Exception ex)
        {
            feedback.Text = UserFeedback.Message(ex);
            feedback.TextColor = StatusColors.Error;
        }
        finally
        {
            IsBusy = false;
            controls.IsEnabled = true;
        }
    }
}