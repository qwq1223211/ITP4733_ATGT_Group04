using System;

namespace CarRepair
{
    public sealed class CabinCircuit
    {
        public bool Repaired { get; private set; }
        public bool CarDropout { get; private set; }
        public bool BenchDropout { get; private set; }
        public bool CarPassed => carStages == 7;
        public bool BenchPassed => benchStages == 7;
        public bool Verified => (benchStages & 2) != 0 && CarPassed;
        public int VerifiedCarDetents => carStages;
        public int VerifiedBenchDetents => benchStages;
        public bool Output { get; private set; }
        int carStages, benchStages, lastSpeed;
        bool lastBench;
        float dwell, observedDwell;

        public void Interrupt()
        {
            lastSpeed = 0;
            dwell = observedDwell = 0;
            Output = false;
        }

        public void DisconnectCar()
        {
            carStages = 0;
            Interrupt();
        }

        public void Sample(int speed, bool powered, bool bench, float seconds)
        {
            Sample(speed,powered,bench,seconds,true);
        }

        public void Sample(int speed, bool powered, bool bench, float seconds, bool observed)
        {
            if (!powered || speed < 1 || speed > 3) { Interrupt(); return; }
            if (speed != lastSpeed || bench != lastBench) dwell = observedDwell = 0;
            lastSpeed = speed;
            lastBench = bench;
            dwell += Math.Max(0, seconds);
            bool intermittent = speed == 2 && !Repaired;
            Output = !intermittent || (dwell < .24f || dwell % 1.05f < .18f);
            if (!observed) { observedDwell=0; return; }
            observedDwell+=Math.Max(0,seconds);
            if (intermittent && observedDwell >= .42f && !Output)
            {
                if (bench) BenchDropout = true;
                else CarDropout = true;
            }
            if (!Repaired || observedDwell < .8f) return;
            if (bench) benchStages |= 1 << (speed - 1);
            else carStages |= 1 << (speed - 1);
        }

        public bool Clean(int contact, bool live, bool lidOpen)
        {
            if (live || !lidOpen || contact != 2 || Repaired) return false;
            Repaired = true;
            return true;
        }
    }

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
