using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    internal sealed class MahoragaAdaptation
    {
        internal enum Phenomenon { Impact, BlackFlash, Blue, Red, Purple, Slash, Infinity, UnlimitedVoid }

        private sealed class Analysis
        {
            internal int Stage;
            internal float CompleteAt;
        }

        private readonly Dictionary<Phenomenon, Analysis> analysis = new Dictionary<Phenomenon, Analysis>();
        private readonly HashSet<long> blueExposures = new HashSet<long>();
        private float elapsed;
        private Phenomenon latest;

        internal int WheelTurns { get; private set; }
        internal float WheelAngle { get; private set; }

        internal int StageOf(Phenomenon phenomenon) =>
            analysis.TryGetValue(phenomenon, out var entry) ? entry.Stage : 0;

        internal bool HasObserved(Phenomenon phenomenon) => analysis.ContainsKey(phenomenon);

        internal int ObserveBlue(long attackId, bool paused = false) =>
            !paused && blueExposures.Add(attackId) ? Observe(Phenomenon.Blue) : StageOf(Phenomenon.Blue);

        internal int Observe(Phenomenon phenomenon, bool paused = false)
        {
            if (paused) return StageOf(phenomenon);
            latest = phenomenon;
            if (!analysis.TryGetValue(phenomenon, out var entry))
            {
                float duration = phenomenon switch
                {
                    Phenomenon.Impact => 3.5f,
                    Phenomenon.Infinity or Phenomenon.Purple or Phenomenon.UnlimitedVoid => 6f,
                    _ => 4.5f
                };
                entry = new Analysis { CompleteAt = elapsed + duration };
                analysis.Add(phenomenon, entry);
            }
            else entry.CompleteAt -= 1f;
            return entry.Stage;
        }

        internal bool Tick(float deltaTime)
        {
            elapsed += deltaTime;
            bool turned = false;
            foreach (var pair in analysis)
            {
                Analysis entry = pair.Value;
                int limit = pair.Key is Phenomenon.Infinity or Phenomenon.UnlimitedVoid ? 1 : 2;
                if (entry.Stage >= limit || elapsed < entry.CompleteAt) continue;
                entry.Stage++;
                entry.CompleteAt = elapsed + 5f;
                latest = pair.Key;
                WheelTurns++;
                turned = true;
            }
            WheelAngle = Mathf.MoveTowards(WheelAngle, WheelTurns * 45f, deltaTime * 150f);
            return turned;
        }

        internal string Status(bool paused)
        {
            if (paused) return "적응 일시 정지";
            if (analysis.Count == 0) return "적응 대기";
            string name = latest switch
            {
                Phenomenon.Impact => "물리 타격",
                Phenomenon.BlackFlash => "흑섬",
                Phenomenon.Blue => "아오",
                Phenomenon.Red => "아카",
                Phenomenon.Purple => "무라사키",
                Phenomenon.Slash => "참격",
                Phenomenon.Infinity => "무하한",
                _ => "무량공처"
            };
            int stage = StageOf(latest);
            return stage == 0 ? name + " 분석 중" : name + " 적응 " + stage + "단계";
        }
    }
}
