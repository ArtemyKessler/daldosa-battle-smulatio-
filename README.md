# Симуляция боя на Далдосе (Harfagri)

Консольная симуляция боя на Далдосе для проверки баланса. Правила: [docs/rules-v0.md](docs/rules-v0.md), воины и условия: [docs/modifiers-v0.md](docs/modifiers-v0.md).

## Структура

| Проект | Платформа | Что внутри |
| --- | --- | --- |
| `src/Harfagri.Combat.Core` | netstandard2.1, C# 9 | Правила, состояние, кубы, движок партии. Без зависимостей, пойдёт в Unity |
| `src/Harfagri.Combat.Ai` | netstandard2.1, C# 9 | Боты (`IAgent`): Random, Greedy, Heuristic, Lookahead, Noisy; оценка позиции и карта угроз |
| `src/Harfagri.Combat.Sim` | .NET 8 | Консольный прогон партий, сводка, CSV |
| `tests/Harfagri.Combat.Tests` | .NET 8, NUnit 3 | Тесты правил и движка |

## Команды

```
dotnet test
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --games 1000000 --seed 42
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --replay 17 --seed 42
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --games 20000 --a heuristic --b greedy
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --matrix random,greedy,heuristic,lookahead --games 4000
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --tune --games 6000
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --values --a heuristic --games 10000
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --a heuristic --b heuristic --squad-a harald,berserker*2 --rows 20 --storm
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --a heuristic --b heuristic --squad-a luck:3 --squad-b size:13
dotnet run -c Release --project src/Harfagri.Combat.Sim -- --rating default --a heuristic --b heuristic --games 2000
```

## Боты

| Бот | Как играет |
| --- | --- |
| `random` | Случайный допустимый ход |
| `greedy` | Берёт, если может; иначе активирует; иначе двигает самую продвинутую фишку |
| `heuristic` | Пробует каждый ход и выбирает лучшую позицию: материал, активные фишки, шанс потерять/взять фишку на следующем броске |
| `lookahead` | Перебор на один бросок вперёд: 16 бросков противника и его лучший ответ. Примерно в 100 раз медленнее |
| `имя~N` | N% случайных ходов: шкала сложности (`heuristic~25`) |
| `имя#T` | Порог траты удачи (по умолчанию 4; `#99` — не тратит). Greedy тратит удачу только на пропавший бросок |
| `имя!N` | Сдаётся, когда шанс по таблице «свои / чужие фишки» ниже N % |
| `имя@a,b,c,d` | Свои веса оценки: материал, активные, угроза своим, угроза чужим (`heuristic@5,3,7,1.5`) |

Флаги прогона: `--squad-a типы`, `--squad-b типы` (warrior, veteran, berserker, shieldbearer, archer, harald; от кормы, `*N` — повтор), `--storm`, `--values`, `--a бот`, `--b бот`, `--matrix боты,через,запятую`, `--tune`, `--weights a,b,c,d`, `--games N`, `--seed S`, `--rows L`, `--dice fair|bag`, `--threads T`, `--csv путь`,
`--max-throws N`, `--sternmost`, `--lose-at-zero` (выключить проигрыш при одной фишке), `--no-sum`, `--capture-mid`, `--ready-at N` (где встают готовые к бою, -1 = по списку), `--unit kind:key=val` (поменять способность, см. docs/modifiers-v0.md).

Удача и сила (docs/luck-v0.md): в отряде `size:12` — число фишек, `luck:2` — стартовая удача; `--reroll-one N`, `--reroll-both N` (цена переброса), `--rerolls-per-throw N`, `--reroll-pass-only`, `--luck-on-loss N`, `--luck-on-pass N`, `--luck-max N`; `--rating default` или `--rating "отряд;отряд;..."` — рейтинг отрядов в Эло и формула «очки фишек».

Стычка и сдача (docs/skirmish-v0.md): `--pieces 8` — фишек у каждого; `--endgame` — таблица «шанс победы по числу фишек», хвост партии и разбор порога сдачи; бот `heuristic!5` сдаётся при шансе ниже 5 %. Шторм: `--storm`, варианты `--storm-shift N`, `--storm-overboard 0|1`, `--storm-no-sum 0|1`, `--storm-shot-min N`.

Партия №i однозначно задаётся базовым сидом и номером: `--replay i` печатает её по броскам с доской
(нос слева, корма справа; `a`/`b` — неактивные фишки, `A`/`B` — активные).

## Детерминизм

Кубы и боты используют свой `Pcg32`, а не `System.Random`/`UnityEngine.Random`. Один сид и одни решения
дают одну и ту же партию на любой платформе. В правилах нет float и обхода словарей.
