using System;
using System.Globalization;
using Harfagri.Combat.Core.Rules;
using Harfagri.Combat.Core.State;

namespace Harfagri.Combat.Sim
{
    /// <summary>
    /// Изменение параметров типа фишки из консоли: "veteran:start=easy", "shieldbearer:blocks=1,lives=2,guards=0".
    /// Ключи: start=dalled|easy|none, bonus=N, guards=0|1, across=0|1, blocks=0|1, lives=N, shoot=0|1, shotmin=N, undalled=0|1 (стреляет неактивным), spread=0|1 (и по диагонали).
    /// </summary>
    public static class UnitOverride
    {
        public static void Apply(RulesConfig rules, string spec)
        {
            int colon = spec.IndexOf(':');
            if (colon < 0) throw new ArgumentException($"--unit: ожидается тип:ключ=значение, получено {spec}");
            if (!Enum.TryParse<PieceKind>(spec.Substring(0, colon), true, out var kind))
                throw new ArgumentException($"--unit: неизвестный тип {spec.Substring(0, colon)}");
            var u = rules.Units[(int)kind];
            foreach (var kv in spec.Substring(colon + 1).Split(','))
            {
                var parts = kv.Split('=');
                if (parts.Length != 2) throw new ArgumentException($"--unit: плохая пара {kv}");
                string key = parts[0].Trim().ToLowerInvariant(), val = parts[1].Trim().ToLowerInvariant();
                bool B() => val == "1" || val == "true" || val == "да";
                int N() => int.Parse(val, CultureInfo.InvariantCulture);
                switch (key)
                {
                    case "start":
                        u.StartsDalled = val == "dalled";
                        u.EasyActivation = val == "easy";
                        if (val != "dalled" && val != "easy" && val != "none") throw new ArgumentException("start: dalled, easy или none");
                        break;
                    case "bonus": u.StepBonus = N(); break;
                    case "guards": u.Guards = B(); break;
                    case "across": u.GuardsAcross = B(); break;
                    case "blocks": u.BlocksJumps = B(); break;
                    case "lives": u.Lives = N(); break;
                    case "shoot": u.CanShoot = B(); break;
                    case "shotmin": u.ShotMinDie = N(); break;
                    case "undalled": u.ShootsUndalled = B(); break;
                    case "spread": u.ShotSpread = B(); break;
                    default: throw new ArgumentException($"--unit: неизвестный ключ {key}");
                }
            }
        }
    }
}
