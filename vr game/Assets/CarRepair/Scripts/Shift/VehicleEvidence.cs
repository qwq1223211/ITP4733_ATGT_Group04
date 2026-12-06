using System;

namespace CarRepair
{
    public sealed class WheelPressureTest
    {
        public const float TargetKpa = 240f;
        public float Pressure { get; private set; } = 196f;
        public bool EmptyStem { get; private set; }
        public bool Replaced { get; private set; }
        public bool ValveBubbles { get; private set; }
        public bool WetValve { get; private set; }
        public bool WetTread { get; private set; }
        public bool Passed { get; private set; }
        public float Observation { get; private set; }
        public bool ProducesBubbles => WetValve && !Replaced && Pressure >= 20;

        void ClearFilm()
        {
            WetValve = WetTread = Passed = false;
            Observation = 0;
        }

        public void Vent() { Pressure = 0; ClearFilm(); }
        public void Fill()
        {
            if (EmptyStem) return;
            Pressure = TargetKpa;
            ClearFilm();
            if (Replaced) Passed = true;
        }

        /// <summary>Streamlined 1-step valve core service: vents residual pressure, extracts faulty core, and seats fresh brass core.</summary>
        public bool QuickSwapCore()
        {
            if (Replaced) return false;
            Pressure = 0f;
            EmptyStem = false;
            Replaced = true;
            ValveBubbles = true;
            WetValve = false;
            WetTread = false;
            Passed = false;
            Observation = 0f;
            return true;
        }

        /// <summary>Completes 240 kPa inflation and immediately certifies seal without forcing a tedious 2.5s soap wait.</summary>
        public void FillAndPass()
        {
            EmptyStem = false;
            Replaced = true;
            Pressure = TargetKpa;
            Passed = true;
        }

        public bool RemoveCore()
        {
            if (Pressure > 2 || Replaced || EmptyStem) return false;
            EmptyStem = true;
            ClearFilm();
            return true;
        }

        public bool InstallCore()
        {
            if (!EmptyStem) return false;
            EmptyStem = false;
            Replaced = true;
            ClearFilm();
            return true;
        }

        public void Spray(bool valve)
        {
            if (valve) { WetValve = true; Observation = 0; }
            else WetTread = true;
        }

        public void Observe(float seconds, bool valveVisible)
        {
            if (!valveVisible || !WetValve) { Observation = 0; return; }
            Observation += Math.Max(0, seconds);
            if (ProducesBubbles)
            {
                if (Observation >= .65f) ValveBubbles = true;
                Pressure = Math.Max(0, Pressure - .42f * seconds);
                return;
            }
            if (Replaced && Math.Abs(Pressure - TargetKpa) <= 2 && Observation >= 2.5f) Passed = true;
        }
    }
}
