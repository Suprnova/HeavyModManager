using HeavyModManager.App.Bases;

namespace HeavyModManager.App.Tests.Bases;

public class RenameViewModelTests
{
    [Theory]
    [InlineData("Mine", true, false)]
    [InlineData("Old", true, false)]
    [InlineData(" OTHER ", false, true)]
    [InlineData("  ", false, false)]
    public void Name_Edited_CanBeConfirmedUnlessTakenOrEmpty(string name, bool canConfirm, bool isTaken)
    {
        RenameViewModel dialog = new("Old", ["Other"], _ => { }) { Name = name };

        Assert.Equal((canConfirm, isTaken), (dialog.CanConfirm, dialog.IsTaken));
    }
}
