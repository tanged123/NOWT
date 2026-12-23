using System.Collections.Generic;
using NOWT.LockOverhaul;
using Xunit;

namespace NOWT.Tests
{
    public class MultiLockTests
    {
        private sealed class U { public string Name; public override string ToString() => Name; }

        private static readonly U A = new U { Name = "A" }, B = new U { Name = "B" }, C = new U { Name = "C" };

        // ---- HowToSend ---------------------------------------------------------------------------

        [Fact]
        public void OnlyTargetSelected_LaunchesAsIs()
        {
            Assert.Equal(MultiLock.Send.AsIs, MultiLock.HowToSend(new List<U> { A }, A, selectOnFire: false));
        }

        [Fact]
        public void TargetAmongSeveral_NarrowsForTheLaunchOnly()
        {
            Assert.Equal(MultiLock.Send.Temporary, MultiLock.HowToSend(new List<U> { A, B, C }, B, selectOnFire: false));
            Assert.Equal(MultiLock.Send.Temporary, MultiLock.HowToSend(new List<U> { A, B }, A, selectOnFire: false));
        }

        [Fact]
        public void TargetNotSelected_WithSelectOnFire_BecomesTheSelection()
        {
            Assert.Equal(MultiLock.Send.Replace, MultiLock.HowToSend(new List<U> { A, B }, C, selectOnFire: true));
            Assert.Equal(MultiLock.Send.Replace, MultiLock.HowToSend(new List<U>(), C, selectOnFire: true));
        }

        [Fact]
        public void SalvoTargetsAreTheWholeSelection_LaunchAsIs()
        {
            Assert.Equal(MultiLock.Send.AsIs, MultiLock.HowToSend(new List<U> { A, B, C }, new List<U> { C, A, B }, selectOnFire: false));
        }

        [Fact]
        public void SalvoAtSomeOfTheSelection_NarrowsForTheLaunchOnly()
        {
            Assert.Equal(MultiLock.Send.Temporary, MultiLock.HowToSend(new List<U> { A, B, C }, new List<U> { A, C }, selectOnFire: false));
        }

        [Fact]
        public void SalvoWithAnUnselectedTarget_WithSelectOnFire_BecomesTheSelection()
        {
            Assert.Equal(MultiLock.Send.Replace, MultiLock.HowToSend(new List<U> { A, B }, new List<U> { A, C }, selectOnFire: true));
        }

        [Fact]
        public void UnselectedTarget_WithoutSelectOnFire_KeepsTheSelection()
        {
            Assert.Equal(MultiLock.Send.Temporary, MultiLock.HowToSend(new List<U> { A, B }, C, selectOnFire: false));
            Assert.Equal(MultiLock.Send.Temporary, MultiLock.HowToSend(new List<U>(), C, selectOnFire: false));
            Assert.Equal(MultiLock.Send.Temporary, MultiLock.HowToSend(new List<U> { A, B }, new List<U> { A, C }, selectOnFire: false));
        }

        // ---- ShotsForPress -----------------------------------------------------------------------

        [Fact]
        public void Salvo_FiresAtEveryFinishedLockInLockOrder()
        {
            var shots = MultiLock.ShotsForPress(new[] { true, false, true, true }, new float?[] { 3f, null, null, 1f }, salvo: true);
            Assert.Equal(new[] { 0, 2, 3 }, shots);
        }

        [Fact]
        public void NoSalvo_FiresAtTheNextLockOnly()
        {
            var shots = MultiLock.ShotsForPress(new[] { true, false, true }, new float?[] { 3f, null, null }, salvo: false);
            Assert.Equal(new[] { 2 }, shots);
        }

        [Fact]
        public void NothingFinished_NoShots()
        {
            Assert.Empty(MultiLock.ShotsForPress(new[] { false, false }, new float?[] { null, null }, salvo: true));
            Assert.Empty(MultiLock.ShotsForPress(new[] { false }, new float?[] { null }, salvo: false));
        }

        // ---- NextShot ----------------------------------------------------------------------------

        [Fact]
        public void NothingLocked_NoShot()
        {
            Assert.Equal(-1, MultiLock.NextShot(new bool[0], new float?[0]));
            Assert.Equal(-1, MultiLock.NextShot(new[] { false, false }, new float?[] { null, null }));
        }

        [Fact]
        public void FirstLockStartedGoesFirst()
        {
            Assert.Equal(0, MultiLock.NextShot(new[] { true, true, true }, new float?[] { null, null, null }));
        }

        [Fact]
        public void SkipsLocksStillSearching()
        {
            Assert.Equal(1, MultiLock.NextShot(new[] { false, true, true }, new float?[] { null, null, null }));
        }

        [Fact]
        public void UnshotTargetBeatsOneAlreadyShotAt()
        {
            Assert.Equal(1, MultiLock.NextShot(new[] { true, true }, new float?[] { 5f, null }));
        }

        [Fact]
        public void AllShotAt_LongestWaitingGoesNext()
        {
            Assert.Equal(2, MultiLock.NextShot(new[] { true, true, true }, new float?[] { 4f, 6f, 3f }));
        }

        [Fact]
        public void PressesWalkThroughEveryLockedTargetInTurn()
        {
            var locked = new[] { true, true, true };
            var last = new float?[] { null, null, null };
            var order = new List<int>();
            for (int press = 0; press < 6; press++)
            {
                int i = MultiLock.NextShot(locked, last);
                order.Add(i);
                last[i] = press; // the time of this press
            }
            Assert.Equal(new[] { 0, 1, 2, 0, 1, 2 }, order);
        }

        [Fact]
        public void LockFinishingLater_GetsItsMissileBeforeSecondShots()
        {
            var locked = new[] { true, false, true };
            var last = new float?[] { null, null, null };
            Assert.Equal(0, MultiLock.NextShot(locked, last)); last[0] = 1f;
            Assert.Equal(2, MultiLock.NextShot(locked, last)); last[2] = 2f;
            locked[1] = true; // B finishes locking
            Assert.Equal(1, MultiLock.NextShot(locked, last));
        }
    }
}
