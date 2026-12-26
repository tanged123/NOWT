using System;
using NOWT.MouseFlight;
using Xunit;

namespace NOWT.Tests
{
    public class TurnShareTests
    {
        private const float Dt = 0.02f, Default = 0.4f;

        [Fact]
        public void RollAmountOneIsTheOldBehaviour()
        {
            float follow = 0f;
            Assert.Equal(0f, TurnShare.Flat(1f));
            Assert.Equal(1f, TurnShare.ZoneScale(1f));
            Assert.Equal(5f, TurnShare.BankError(5f, 3f, TurnShare.RudderZone(1f), ref follow, Dt));
            Assert.Equal(7f, TurnShare.YawCommand(7f, 2f, 1f, TurnShare.Flat(1f)), 3);
            Assert.Equal(0f, TurnShare.HoldRudder(0f, 3f, TurnShare.RudderZone(1f), TurnShare.Flat(1f), Dt));
            Assert.Equal(0.5f, TurnShare.HeliBankShare(19f, 8f, 30f, 1f), 3);
            Assert.Equal(10f, TurnShare.HeliSlowBank(20f, 9f, TurnShare.Flat(1f)), 3);
            Assert.Equal(1f, TurnShare.HeliPedals(0f, TurnShare.Flat(1f)));
        }

        [Fact]
        public void SmallErrorsBankLateAndBigOnesAtOnce()
        {
            float zone = TurnShare.RudderZone(Default), follow = 0f;
            Assert.True(TurnShare.BankError(3f, 0f, zone, ref follow, Dt) < 0.1f); // the rudder goes first
            for (int i = 0; i < 250; i++) TurnShare.BankError(3f, 0f, zone, ref follow, Dt);
            Assert.Equal(3f, TurnShare.BankError(3f, 0f, zone, ref follow, Dt), 1); // still there: bank it off

            follow = 0f;
            Assert.True(TurnShare.BankError(15f, 0f, zone, ref follow, Dt) > 11f);
            follow = 0f;
            Assert.True(TurnShare.BankError(-15f, 0f, zone, ref follow, Dt) < -11f);
        }

        [Fact]
        public void PathSwingsAfterTheNose()
        {
            float follow = 0f, bank = 0f;
            // On the mark, but with the nose held 4 degrees right of the path: sliding left of the nose.
            for (int i = 0; i < 250; i++) bank = TurnShare.BankError(0f, -4f, TurnShare.RudderZone(Default), ref follow, Dt);
            Assert.InRange(bank, 1.5f, 2.5f);
        }

        [Fact]
        public void OnlyLooseYawControlIsAskedForMore()
        {
            Assert.Equal(9f, TurnShare.YawCommand(3f, 0f, 1f, 1f), 3);
            Assert.Equal(3f, TurnShare.YawCommand(3f, 0f, 4f, 1f), 3);
            Assert.Equal(3f, TurnShare.YawCommand(3f, 3f, 1f, 1f), 3); // at the wanted rate there is nothing to add
        }

        [Fact]
        public void HeldRudderStaysBoundedAndLeaksAway()
        {
            float held = 0f, zone = TurnShare.RudderZone(Default);
            for (int i = 0; i < 5000; i++) held = TurnShare.HoldRudder(held, 3f, zone, 1f, Dt);
            Assert.Equal(TurnShare.MaxHold, held, 2);
            for (int i = 0; i < 150; i++) held = TurnShare.HoldRudder(held, 40f, zone, 1f, Dt);
            Assert.True(held < 0.1f);
        }

        /// <summary>
        /// A stock jet's nose on its rudder alone, wings level: the game's yaw law (tightness times rate error), a fin that
        /// pulls the nose back to the path, and a path that hardly turns.
        /// </summary>
        [Theory]
        [InlineData(1f, 50f, 3f)]
        [InlineData(3.5f, 50f, 3f)]
        [InlineData(4f, 150f, 2f)]  // thrust vectoring
        [InlineData(1f, 15f, 3f)]   // weak rudder
        public void RudderGetsTheNoseCloserWithoutSwinging(float tightness, float power, float fin)
        {
            float before = Nose(1f, tightness, power, fin, out _), now = Nose(Default, tightness, power, fin, out float peak);
            Assert.True(Math.Abs(4f - now) < Math.Abs(4f - before), $"{now} vs {before}");
            Assert.True(peak < 5.2f, $"overshot to {peak}");
        }

        private static float Nose(float amount, float tightness, float power, float fin, out float peak)
        {
            float nose = 0f, rate = 0f, held = 0f, flat = TurnShare.Flat(amount);
            peak = 0f;
            for (float t = 0f; t < 4f; t += Dt)
            {
                float err = 4f - nose;
                held = TurnShare.HoldRudder(held, err, TurnShare.RudderZone(amount), flat, Dt);
                float cmd = TurnShare.YawCommand(1.38f * err, rate, tightness, flat) + held;
                float rudder = HeliKeysMath.Clamp(tightness * (cmd - rate) / 57.3f, -1f, 1f);
                rate += (power * rudder - 0.8f * rate - fin * nose) * Dt;
                nose += rate * Dt;
                peak = Math.Max(peak, nose);
            }
            return nose;
        }

        [Fact]
        public void HelicopterTurnsOnTheMastWhenSlowAndBanksWithSpeed()
        {
            Assert.Equal(0f, TurnShare.HeliBankShare(15f, 8f, 30f, Default));
            Assert.InRange(TurnShare.HeliBankShare(30f, 8f, 30f, Default), 0.2f, 0.5f);
            Assert.Equal(1f, TurnShare.HeliBankShare(60f, 8f, 30f, Default)); // the airflow holds the nose here
            Assert.Equal(1f, TurnShare.HeliBankShare(70f, 8f, 30f, 0f));
            Assert.Equal(0f, TurnShare.HeliSlowBank(60f, 0f, TurnShare.Flat(Default))); // no lean into the turn
        }

        /// <summary>Quarter turn to the right at 10 m/s: the nose gets there on the pedals, and leaning only stops the slide.</summary>
        [Fact]
        public void SlowQuarterTurnEndsFlyingWhereTheNosePoints()
        {
            float heading = 0f, rate = 0f, bank = 0f, most = 0f, vx = 0f, vz = 10f, flat = TurnShare.Flat(Default);
            float arrived = -1f;
            for (float t = 0f; t < 20f; t += Dt)
            {
                double h = heading * Math.PI / 180.0;
                float side = (float)(vx * Math.Cos(h) - vz * Math.Sin(h));
                float err = 90f - heading;
                float stick = HeliKeysMath.Clamp(0.05f * TurnShare.HeliPedals(0f, flat) * err - 0.03f * rate, -1f, 1f);
                rate += (stick * 46f - rate) * Dt / 0.4f;
                heading += rate * Dt;
                bank += (TurnShare.HeliSlowBank(err, side, flat) - bank) * Dt / 0.5f;
                float a = 9.81f * (float)Math.Tan(bank * Math.PI / 180.0);
                vx += a * (float)Math.Cos(h) * Dt;
                vz -= a * (float)Math.Sin(h) * Dt;
                most = Math.Max(most, Math.Abs(bank));
                if (arrived < 0f && Math.Abs(err) < 5f) arrived = t;
                Assert.True(heading < 95f);
            }
            Assert.InRange(arrived, 0f, 5f);
            Assert.True(most <= HeliKeysMath.MaxDriftLean, $"banked {most}");
            Assert.True(Math.Abs(vz) < 1f, $"still sliding at {vz} m/s");
        }
    }
}
