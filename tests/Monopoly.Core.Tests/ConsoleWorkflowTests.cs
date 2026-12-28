using Monopoly.ConsoleApp;

namespace Monopoly.Core.Tests;

public class ConsoleWorkflowTests
{
    [Fact]
    public void Run_StepsForward_BacksUpClearingPrevious_AndCompletes()
    {
        var cleared = new List<int>();
        var visits = new List<string>();
        var step2BackOnce = true;

        var wf = new ConsoleWorkflow();
        wf.AddStep("step1", () =>
        {
            visits.Add("step1");
            return (StepOutcome.Next, 4);
        }, lines => cleared.Add(lines));

        wf.AddStep("step2", () =>
        {
            visits.Add("step2");
            if (step2BackOnce)
            {
                step2BackOnce = false;
                return (StepOutcome.Back, 6);
            }
            return (StepOutcome.Complete, 6);
        }, lines => cleared.Add(lines));

        var result = wf.Run();

        Assert.True(result);
        Assert.Equal(["step1", "step2", "step1", "step2"], visits);
        Assert.Equal([0, 0], cleared);
    }

    [Fact]
    public void Run_CancelOnFirstStep_ReturnsFalse()
    {
        var wf = new ConsoleWorkflow();
        wf.AddStep("step1", () => (StepOutcome.Cancel, 2));

        Assert.False(wf.Run());
    }

    [Fact]
    public void ComputeGridLayout_UsesSingleColumnWhenRoomAllows_AndMultiColumnWhenTight()
    {
        Assert.Equal((1, 13), ConsoleWorkflow.ComputeGridLayout(13, availableRows: 15, windowWidth: 120, colWidth: 36));
        Assert.Equal((2, 7), ConsoleWorkflow.ComputeGridLayout(13, availableRows: 8, windowWidth: 120, colWidth: 36));
        Assert.Equal((3, 5), ConsoleWorkflow.ComputeGridLayout(13, availableRows: 5, windowWidth: 120, colWidth: 36));
        Assert.Equal((2, 7), ConsoleWorkflow.ComputeGridLayout(13, availableRows: 3, windowWidth: 80, colWidth: 36));
    }
}
