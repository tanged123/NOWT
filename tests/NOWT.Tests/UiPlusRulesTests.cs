using NOWT;
using Xunit;

namespace NOWT.Tests
{
    // UiPlusSplit is internal, so cases pass it as int.
    public class UiPlusRulesTests
    {
        [Theory]
        [InlineData(false, true, false, (int)UiPlusSplit.NowtRunsAll)]  // no UI Plus
        [InlineData(false, true, true, (int)UiPlusSplit.NowtRunsAll)]   // no UI Plus: sharing means nothing
        [InlineData(true, false, false, (int)UiPlusSplit.NowtRunsAll)]  // Defer To UI Plus off: both draw
        [InlineData(true, false, true, (int)UiPlusSplit.NowtRunsAll)]
        [InlineData(true, true, false, (int)UiPlusSplit.UiPlusRunsAll)] // the default with UI Plus: unchanged behaviour
        [InlineData(true, true, true, (int)UiPlusSplit.Shared)]
        public void Split(bool installed, bool defer, bool share, int expected)
        {
            Assert.Equal(expected, (int)UiPlusRules.Split(installed, defer, share));
        }

        [Theory]
        [InlineData((int)UiPlusSplit.NowtRunsAll, false, true)]
        [InlineData((int)UiPlusSplit.NowtRunsAll, true, true)]
        [InlineData((int)UiPlusSplit.UiPlusRunsAll, true, false)]
        [InlineData((int)UiPlusSplit.UiPlusRunsAll, false, false)]
        [InlineData((int)UiPlusSplit.Shared, true, true)]
        [InlineData((int)UiPlusSplit.Shared, false, false)]
        public void NowtRuns(int split, bool keep, bool expected)
        {
            Assert.Equal(expected, UiPlusRules.NowtRuns((UiPlusSplit)split, keep));
        }
    }
}
