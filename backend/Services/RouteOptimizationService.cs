using backend.Models;
using System.Diagnostics;

namespace backend.Services;

/// <summary>
/// Оптимизирует открытый маршрут (без обязательного возврата в депо)
/// сначала минимизирует суммарное время перемещений от выбранной стартовой
/// остановки, затем учитывает срочность и просрочку в пределах 10% допустимого
/// отклонения от кратчайшего маршрута.
/// Для 12 и менее остановок используется точное динамическое программирование;
/// для большего числа — эвристический поиск с локальными улучшениями.
/// </summary>
public sealed class RouteOptimizationService
{
    private const double AverageSpeedKmh = 30.0;
    private const double DuePenaltyMultiplier = 2.0;
    private const int ExactLimit = 12;
    private const int HeuristicTimeLimitMs = 1800;
    // Допускаем не более 10% дополнительного пробега ради более срочных работ.
    private const double MaxTravelDetourRatio = 0.10;

    public RouteOptimizationResult Optimize(IReadOnlyList<RouteTaskInput> input, DateTime nowUtc)
    {
        var tasks = input
            .Where(x => x.Latitude.HasValue && x.Longitude.HasValue)
            .Select(x => Prepare(x, nowUtc))
            .ToList();

        if (tasks.Count == 0)
        {
            return new RouteOptimizationResult
            {
                Stops = new List<OptimizedRouteStop>(),
                OptimizationMethod = "Нет задач с координатами для расчёта",
                IsGloballyOptimal = true,
                ObjectiveValue = 0,
                BaselineObjectiveValue = 0,
                ImprovementPercent = 0
            };
        }

        var travelMinutes = BuildTravelMatrix(tasks);
        var priorityBaseline = BuildPriorityBaseline(tasks);

        // Сначала выбираем стартовую остановку по прежней модели срочности.
        // Затем, не меняя старт, минимизируем суммарное время перемещений.
        // В пределах 10% от кратчайшего пути срочность и сроки остаются
        // вторичным критерием выбора последовательности.
        int[] priorityOrder;
        int[] bestOrder;
        bool globallyOptimal;
        string method;

        if (tasks.Count <= ExactLimit)
        {
            priorityOrder = SolveExactParetoDp(tasks, travelMinutes);
            bestOrder = SolveExactParetoDp(
                tasks,
                travelMinutes,
                fixedStart: priorityOrder[0],
                maxTravelDetourRatio: MaxTravelDetourRatio);
            globallyOptimal = true;
            method = $"Точное динамическое программирование: кратчайший маршрут от выбранной приоритетной стартовой точки; среди маршрутов с отклонением не более {MaxTravelDetourRatio:P0} выбрана последовательность с минимальным штрафом за ожидание и просрочку ({tasks.Count} остановок)";
        }
        else
        {
            priorityOrder = SolveByMultiStartLocalSearch(tasks, travelMinutes, priorityBaseline);
            bestOrder = SolveDistanceConstrainedLocalSearch(
                tasks, travelMinutes, priorityOrder[0], MaxTravelDetourRatio);
            globallyOptimal = false;
            method = $"Эвристический поиск кратчайшего маршрута с локальными улучшениями; затем оптимизация срочности в пределах {MaxTravelDetourRatio:P0} дополнительного пробега. Глобальный оптимум для {tasks.Count} остановок не доказан";
        }

        var baselineTravelMinutes = SumTravelMinutes(priorityOrder, travelMinutes);
        var optimizedTravelMinutes = SumTravelMinutes(bestOrder, travelMinutes);
        var baseline = Math.Max(0.000001, baselineTravelMinutes);
        var improvement = Math.Max(0, (baselineTravelMinutes - optimizedTravelMinutes) / baseline * 100.0);
        var optimizedPriorityCost = Evaluate(bestOrder, tasks, travelMinutes);

        var stops = new List<OptimizedRouteStop>(bestOrder.Length);
        double elapsed = 0;
        double totalDistance = 0;
        double totalTravel = 0;
        int totalService = 0;

        for (var position = 0; position < bestOrder.Length; position++)
        {
            var taskIndex = bestOrder[position];
            var task = tasks[taskIndex];
            var travel = position == 0 ? 0 : travelMinutes[bestOrder[position - 1], taskIndex];
            var distance = position == 0 ? 0 : HaversineKm(
                tasks[bestOrder[position - 1]].Input.Latitude!.Value,
                tasks[bestOrder[position - 1]].Input.Longitude!.Value,
                task.Input.Latitude!.Value,
                task.Input.Longitude!.Value);

            elapsed += travel + task.ServiceMinutes;
            totalDistance += distance;
            totalTravel += travel;
            totalService += task.ServiceMinutes;

            stops.Add(new OptimizedRouteStop
            {
                Sequence = position + 1,
                AtmId = task.Input.AtmId,
                AtmNumber = task.Input.AtmNumber,
                Address = task.Input.Address,
                Latitude = task.Input.Latitude!.Value,
                Longitude = task.Input.Longitude!.Value,
                TicketCount = task.Input.TicketCount,
                TicketNumbers = task.Input.TicketNumbers,
                WorkDescription = task.Input.WorkDescription,
                RepairMinutes = task.ServiceMinutes,
                TravelMinutes = (int)Math.Ceiling(travel),
                CompletionMinutes = (int)Math.Ceiling(elapsed),
                PriorityWeight = Math.Round(task.PriorityWeight, 2),
                DueDate = task.Input.DueDate,
                AtmStatus = task.Input.AtmStatus,
                OutOfServiceSince = task.Input.OutOfServiceSince
            });
        }

        return new RouteOptimizationResult
        {
            Stops = stops,
            TotalDistanceKm = Math.Round(totalDistance, 2),
            TotalTravelMinutes = (int)Math.Ceiling(totalTravel),
            TotalServiceMinutes = totalService,
            TotalDurationMinutes = (int)Math.Ceiling(totalTravel) + totalService,
            ObjectiveValue = Math.Round(optimizedTravelMinutes, 2),
            BaselineObjectiveValue = Math.Round(baselineTravelMinutes, 2),
            ImprovementPercent = Math.Round(improvement, 1),
            IsGloballyOptimal = globallyOptimal,
            OptimizationMethod = method,
            ModelDescription = $"Двухэтапная модель: сначала минимизируется суммарное время перемещений от стартовой остановки, выбранной по срочности; затем среди маршрутов не длиннее кратчайшего более чем на {MaxTravelDetourRatio:P0} минимизируется взвешенное время завершения работ и штраф за просрочку. Веса учитывают технический статус и длительность простоя. Вторичный штраф выбранного маршрута: {Math.Round(optimizedPriorityCost, 2)}.",
            RouteStartPolicy = "Открытый маршрут: стартовая остановка выбирается по приоритету неисправности, просрочке и простою; далее порядок оптимизируется по расстоянию. Возврат в депо не учитывается, так как координаты базы инженера не заданы.",
            DistanceModel = $"Расстояние по формуле гаверсинуса; время движения оценено при средней скорости {AverageSpeedKmh:0} км/ч. Это модель порядка посещения, не дорожная навигация."
        };
    }

    private static PreparedTask Prepare(RouteTaskInput input, DateTime nowUtc)
    {
        var statusBaseWeight = input.AtmStatus switch
        {
            nameof(AtmStatus.OutOfService) => 10.0,
            nameof(AtmStatus.UnderRepair) => 6.0,
            nameof(AtmStatus.NeedsMaintenance) => 3.0,
            _ => 1.0
        };

        var overdueDays = input.DueDate.HasValue && input.DueDate.Value < nowUtc
            ? (nowUtc - input.DueDate.Value).TotalDays
            : 0.0;
        var downtimeDays = input.OutOfServiceSince.HasValue && input.OutOfServiceSince.Value < nowUtc
            ? (nowUtc - input.OutOfServiceSince.Value).TotalDays
            : 0.0;

        var weight = statusBaseWeight
            * (1.0 + 0.20 * Math.Min(overdueDays, 7.0) + 0.10 * Math.Min(downtimeDays, 7.0));

        var deadlineMinutes = input.DueDate.HasValue
            ? Math.Max(0.0, (input.DueDate.Value - nowUtc).TotalMinutes)
            : double.PositiveInfinity;

        return new PreparedTask
        {
            Input = input,
            ServiceMinutes = Math.Max(1, input.ServiceMinutes),
            PriorityWeight = weight,
            DeadlineMinutes = deadlineMinutes
        };
    }

    private static double[,] BuildTravelMatrix(IReadOnlyList<PreparedTask> tasks)
    {
        var n = tasks.Count;
        var matrix = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                if (i == j) continue;
                var distance = HaversineKm(
                    tasks[i].Input.Latitude!.Value,
                    tasks[i].Input.Longitude!.Value,
                    tasks[j].Input.Latitude!.Value,
                    tasks[j].Input.Longitude!.Value);
                matrix[i, j] = distance / AverageSpeedKmh * 60.0;
            }
        }
        return matrix;
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadiusKm = 6371.0;
        static double ToRadians(double value) => value * Math.PI / 180.0;
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = Math.Pow(Math.Sin(dLat / 2.0), 2)
            + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2))
            * Math.Pow(Math.Sin(dLon / 2.0), 2);
        a = Math.Clamp(a, 0.0, 1.0);
        return earthRadiusKm * 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1.0 - a));
    }

    private static double Evaluate(IReadOnlyList<int> order, IReadOnlyList<PreparedTask> tasks, double[,] travel)
    {
        double elapsed = 0;
        double objective = 0;
        var previous = -1;

        foreach (var index in order)
        {
            if (previous >= 0) elapsed += travel[previous, index];
            elapsed += tasks[index].ServiceMinutes;

            var task = tasks[index];
            objective += task.PriorityWeight * elapsed;
            if (!double.IsPositiveInfinity(task.DeadlineMinutes))
            {
                var tardiness = Math.Max(0.0, elapsed - task.DeadlineMinutes);
                objective += DuePenaltyMultiplier * task.PriorityWeight * tardiness;
            }
            previous = index;
        }

        return objective;
    }

    private static int[] BuildPriorityBaseline(IReadOnlyList<PreparedTask> tasks)
    {
        return Enumerable.Range(0, tasks.Count)
            .OrderByDescending(i => tasks[i].PriorityWeight)
            .ThenBy(i => tasks[i].DeadlineMinutes)
            .ThenBy(i => tasks[i].Input.AtmNumber, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Точное DP с несколькими недоминируемыми метками на состоянии (множество, последняя точка).
    /// Метка A доминирует B, если у неё не больше прошедшее время и не больше накопленная целевая функция.
    /// </summary>
    private static int[] SolveExactParetoDp(
        IReadOnlyList<PreparedTask> tasks,
        double[,] travel,
        int? fixedStart = null,
        double? maxTravelDetourRatio = null)
    {
        var n = tasks.Count;
        var stateCount = 1 << n;
        var labels = new List<DpLabel>?[stateCount, n];

        IEnumerable<int> startIndices = fixedStart.HasValue
            ? new[] { fixedStart.Value }
            : Enumerable.Range(0, n);

        foreach (var i in startIndices)
        {
            var elapsed = (double)tasks[i].ServiceMinutes;
            var cost = IncrementalCost(tasks[i], elapsed);
            labels[1 << i, i] = new List<DpLabel>
            {
                new() { Elapsed = elapsed, Cost = cost, Path = new[] { i } }
            };
        }

        for (var mask = 1; mask < stateCount; mask++)
        {
            for (var last = 0; last < n; last++)
            {
                var currentLabels = labels[mask, last];
                if (currentLabels is null) continue;

                foreach (var label in currentLabels.ToArray())
                {
                    for (var next = 0; next < n; next++)
                    {
                        var bit = 1 << next;
                        if ((mask & bit) != 0) continue;

                        var newElapsed = label.Elapsed + travel[last, next] + tasks[next].ServiceMinutes;
                        var newCost = label.Cost + IncrementalCost(tasks[next], newElapsed);
                        var newPath = new int[label.Path.Length + 1];
                        Array.Copy(label.Path, newPath, label.Path.Length);
                        newPath[^1] = next;

                        var nextMask = mask | bit;
                        labels[nextMask, next] ??= new List<DpLabel>();
                        InsertParetoLabel(labels[nextMask, next]!, new DpLabel
                        {
                            Elapsed = newElapsed,
                            Cost = newCost,
                            Path = newPath
                        });
                    }
                }
            }
        }

        var fullMask = stateCount - 1;
        var allFinalLabels = new List<DpLabel>();
        for (var last = 0; last < n; last++)
        {
            var candidates = labels[fullMask, last];
            if (candidates is not null) allFinalLabels.AddRange(candidates);
        }

        if (allFinalLabels.Count == 0)
            return fixedStart.HasValue ? new[] { fixedStart.Value } : Enumerable.Range(0, n).ToArray();

        DpLabel best;
        if (maxTravelDetourRatio.HasValue)
        {
            // Elapsed включает время обслуживания всех остановок. Его сумма
            // постоянна для полного маршрута, поэтому разница Elapsed равна
            // разнице суммарного времени переездов.
            var totalServiceMinutes = tasks.Sum(x => (double)x.ServiceMinutes);
            var shortestElapsed = allFinalLabels.Min(x => x.Elapsed);
            var shortestTravel = Math.Max(0.0, shortestElapsed - totalServiceMinutes);
            var maxAllowedElapsed = totalServiceMinutes
                + shortestTravel * (1.0 + maxTravelDetourRatio.Value);

            var eligible = allFinalLabels
                .Where(x => x.Elapsed <= maxAllowedElapsed + 1e-7)
                .ToList();

            // В пределах допустимого отклонения выбираем минимальную
            // взвешенную задержку работ и штраф за нарушение сроков.
            best = eligible
                .OrderBy(x => x.Cost)
                .ThenBy(x => x.Elapsed)
                .FirstOrDefault()
                ?? allFinalLabels.OrderBy(x => x.Elapsed).ThenBy(x => x.Cost).First();
        }
        else
        {
            best = allFinalLabels
                .OrderBy(x => x.Cost)
                .ThenBy(x => x.Elapsed)
                .First();
        }

        return best.Path;
    }

    private static double IncrementalCost(PreparedTask task, double completionMinutes)
    {
        var value = task.PriorityWeight * completionMinutes;
        if (!double.IsPositiveInfinity(task.DeadlineMinutes))
        {
            value += DuePenaltyMultiplier * task.PriorityWeight
                * Math.Max(0.0, completionMinutes - task.DeadlineMinutes);
        }
        return value;
    }

    private static void InsertParetoLabel(List<DpLabel> labels, DpLabel candidate)
    {
        const double epsilon = 1e-8;
        foreach (var existing in labels)
        {
            if (existing.Elapsed <= candidate.Elapsed + epsilon && existing.Cost <= candidate.Cost + epsilon)
                return;
        }

        for (var i = labels.Count - 1; i >= 0; i--)
        {
            var existing = labels[i];
            if (candidate.Elapsed <= existing.Elapsed + epsilon && candidate.Cost <= existing.Cost + epsilon)
                labels.RemoveAt(i);
        }
        labels.Add(candidate);
    }

    private static int[] SolveByMultiStartLocalSearch(
        IReadOnlyList<PreparedTask> tasks,
        double[,] travel,
        int[] baselineOrder)
    {
        var stopwatch = Stopwatch.StartNew();
        var bestOrder = (int[])baselineOrder.Clone();
        var bestCost = Evaluate(bestOrder, tasks, travel);
        var seedIndices = Enumerable.Range(0, tasks.Count)
            .OrderByDescending(i => tasks[i].PriorityWeight)
            .ThenBy(i => tasks[i].DeadlineMinutes)
            .Take(Math.Min(tasks.Count, 18))
            .ToList();

        foreach (var first in seedIndices)
        {
            if (stopwatch.ElapsedMilliseconds >= HeuristicTimeLimitMs) break;
            var candidate = BuildGreedyFromFirst(first, tasks, travel);
            var candidateCost = Evaluate(candidate, tasks, travel);
            if (candidateCost < bestCost)
            {
                bestOrder = candidate;
                bestCost = candidateCost;
            }
        }

        var seeds = new List<int[]> { bestOrder, (int[])baselineOrder.Clone() };
        foreach (var seed in seeds)
        {
            if (stopwatch.ElapsedMilliseconds >= HeuristicTimeLimitMs) break;
            var improved = ImproveByRelocationAndReversal(seed, tasks, travel, stopwatch);
            var improvedCost = Evaluate(improved, tasks, travel);
            if (improvedCost < bestCost)
            {
                bestOrder = improved;
                bestCost = improvedCost;
            }
        }

        return bestOrder;
    }

    private static double SumTravelMinutes(IReadOnlyList<int> order, double[,] travel)
    {
        double total = 0;
        for (var i = 1; i < order.Count; i++)
            total += travel[order[i - 1], order[i]];
        return total;
    }

    private static int[] SolveDistanceConstrainedLocalSearch(
        IReadOnlyList<PreparedTask> tasks,
        double[,] travel,
        int fixedStart,
        double maxTravelDetourRatio)
    {
        var shortest = BuildNearestNeighborFromFirst(fixedStart, tasks, travel);
        shortest = ImproveByDistanceOnly(shortest, travel);

        var shortestTravel = SumTravelMinutes(shortest, travel);
        var maximumAllowedTravel = shortestTravel * (1.0 + maxTravelDetourRatio) + 1e-7;
        var current = (int[])shortest.Clone();
        var currentPriorityCost = Evaluate(current, tasks, travel);
        var n = current.Length;
        var stopwatch = Stopwatch.StartNew();

        // Второй этап: локально улучшаем срочность, не выходя за лимит пробега.
        for (var pass = 0; pass < 40 && stopwatch.ElapsedMilliseconds < HeuristicTimeLimitMs; pass++)
        {
            int[]? bestCandidate = null;
            var bestCandidateCost = currentPriorityCost;

            for (var left = 1; left < n - 1 && stopwatch.ElapsedMilliseconds < HeuristicTimeLimitMs; left++)
            {
                for (var right = left + 1; right < n; right++)
                {
                    var candidate = (int[])current.Clone();
                    Array.Reverse(candidate, left, right - left + 1);
                    if (SumTravelMinutes(candidate, travel) > maximumAllowedTravel) continue;

                    var cost = Evaluate(candidate, tasks, travel);
                    if (cost + 1e-8 < bestCandidateCost)
                    {
                        bestCandidate = candidate;
                        bestCandidateCost = cost;
                    }
                }
            }

            for (var from = 1; from < n && stopwatch.ElapsedMilliseconds < HeuristicTimeLimitMs; from++)
            {
                for (var to = 1; to < n; to++)
                {
                    if (from == to) continue;
                    var candidate = Relocate(current, from, to);
                    if (SumTravelMinutes(candidate, travel) > maximumAllowedTravel) continue;

                    var cost = Evaluate(candidate, tasks, travel);
                    if (cost + 1e-8 < bestCandidateCost)
                    {
                        bestCandidate = candidate;
                        bestCandidateCost = cost;
                    }
                }
            }

            if (bestCandidate is null) break;
            current = bestCandidate;
            currentPriorityCost = bestCandidateCost;
        }

        return current;
    }

    private static int[] BuildNearestNeighborFromFirst(
        int first,
        IReadOnlyList<PreparedTask> tasks,
        double[,] travel)
    {
        var order = new List<int> { first };
        var remaining = new HashSet<int>(Enumerable.Range(0, tasks.Count));
        remaining.Remove(first);
        var previous = first;

        while (remaining.Count > 0)
        {
            var next = remaining
                .OrderBy(i => travel[previous, i])
                .ThenByDescending(i => tasks[i].PriorityWeight)
                .ThenBy(i => tasks[i].DeadlineMinutes)
                .First();
            order.Add(next);
            remaining.Remove(next);
            previous = next;
        }

        return order.ToArray();
    }

    private static int[] ImproveByDistanceOnly(int[] initial, double[,] travel)
    {
        var current = (int[])initial.Clone();
        var currentTravel = SumTravelMinutes(current, travel);
        var n = current.Length;

        for (var pass = 0; pass < 40; pass++)
        {
            int[]? bestCandidate = null;
            var bestCandidateTravel = currentTravel;

            for (var left = 1; left < n - 1; left++)
            {
                for (var right = left + 1; right < n; right++)
                {
                    var candidate = (int[])current.Clone();
                    Array.Reverse(candidate, left, right - left + 1);
                    var candidateTravel = SumTravelMinutes(candidate, travel);
                    if (candidateTravel + 1e-8 < bestCandidateTravel)
                    {
                        bestCandidate = candidate;
                        bestCandidateTravel = candidateTravel;
                    }
                }
            }

            for (var from = 1; from < n; from++)
            {
                for (var to = 1; to < n; to++)
                {
                    if (from == to) continue;
                    var candidate = Relocate(current, from, to);
                    var candidateTravel = SumTravelMinutes(candidate, travel);
                    if (candidateTravel + 1e-8 < bestCandidateTravel)
                    {
                        bestCandidate = candidate;
                        bestCandidateTravel = candidateTravel;
                    }
                }
            }

            if (bestCandidate is null) break;
            current = bestCandidate;
            currentTravel = bestCandidateTravel;
        }

        return current;
    }

    private static int[] BuildGreedyFromFirst(int first, IReadOnlyList<PreparedTask> tasks, double[,] travel)
    {
        var order = new List<int> { first };
        var remaining = new HashSet<int>(Enumerable.Range(0, tasks.Count));
        remaining.Remove(first);
        var elapsed = (double)tasks[first].ServiceMinutes;
        var previous = first;

        while (remaining.Count > 0)
        {
            var next = remaining
                .Select(i => new
                {
                    Index = i,
                    Travel = travel[previous, i],
                    Finish = elapsed + travel[previous, i] + tasks[i].ServiceMinutes
                })
                .OrderBy(x => IncrementalCost(tasks[x.Index], x.Finish))
                .ThenBy(x => x.Travel)
                .ThenBy(x => tasks[x.Index].Input.AtmNumber, StringComparer.OrdinalIgnoreCase)
                .First();

            order.Add(next.Index);
            remaining.Remove(next.Index);
            elapsed = next.Finish;
            previous = next.Index;
        }

        return order.ToArray();
    }

    private static int[] ImproveByRelocationAndReversal(
        int[] initial,
        IReadOnlyList<PreparedTask> tasks,
        double[,] travel,
        Stopwatch stopwatch)
    {
        var current = (int[])initial.Clone();
        var currentCost = Evaluate(current, tasks, travel);
        var n = current.Length;

        for (var pass = 0; pass < 40 && stopwatch.ElapsedMilliseconds < HeuristicTimeLimitMs; pass++)
        {
            int[]? bestCandidate = null;
            var bestCandidateCost = currentCost;

            // 2-opt: обращение непрерывного участка последовательности.
            for (var left = 0; left < n - 1 && stopwatch.ElapsedMilliseconds < HeuristicTimeLimitMs; left++)
            {
                for (var right = left + 1; right < n; right++)
                {
                    var candidate = (int[])current.Clone();
                    Array.Reverse(candidate, left, right - left + 1);
                    var cost = Evaluate(candidate, tasks, travel);
                    if (cost + 1e-8 < bestCandidateCost)
                    {
                        bestCandidate = candidate;
                        bestCandidateCost = cost;
                    }
                }
            }

            // Relocate: перенос одной остановки в другую позицию.
            for (var from = 0; from < n && stopwatch.ElapsedMilliseconds < HeuristicTimeLimitMs; from++)
            {
                for (var to = 0; to < n; to++)
                {
                    if (from == to) continue;
                    var candidate = Relocate(current, from, to);
                    var cost = Evaluate(candidate, tasks, travel);
                    if (cost + 1e-8 < bestCandidateCost)
                    {
                        bestCandidate = candidate;
                        bestCandidateCost = cost;
                    }
                }
            }

            if (bestCandidate is null) break;
            current = bestCandidate;
            currentCost = bestCandidateCost;
        }

        return current;
    }

    private static int[] Relocate(int[] order, int from, int to)
    {
        var result = (int[])order.Clone();
        var value = result[from];
        if (from < to) Array.Copy(result, from + 1, result, from, to - from);
        else Array.Copy(result, to, result, to + 1, from - to);
        result[to] = value;
        return result;
    }

    private sealed class PreparedTask
    {
        public required RouteTaskInput Input { get; init; }
        public int ServiceMinutes { get; init; }
        public double PriorityWeight { get; init; }
        public double DeadlineMinutes { get; init; }
    }

    private sealed class DpLabel
    {
        public double Elapsed { get; init; }
        public double Cost { get; init; }
        public int[] Path { get; init; } = Array.Empty<int>();
    }
}

public sealed class RouteTaskInput
{
    public int AtmId { get; set; }
    public string AtmNumber { get; set; } = "";
    public string Address { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int TicketCount { get; set; }
    public string TicketNumbers { get; set; } = "";
    public string WorkDescription { get; set; } = "";
    public int ServiceMinutes { get; set; }
    public string AtmStatus { get; set; } = DomainValue.Text(global::backend.Models.AtmStatus.Operational);
    public DateTime? DueDate { get; set; }
    public DateTime? OutOfServiceSince { get; set; }
}

public sealed class OptimizedRouteStop
{
    public int Sequence { get; set; }
    public int AtmId { get; set; }
    public string AtmNumber { get; set; } = "";
    public string Address { get; set; } = "";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public int TicketCount { get; set; }
    public string TicketNumbers { get; set; } = "";
    public string WorkDescription { get; set; } = "";
    public int RepairMinutes { get; set; }
    public int TravelMinutes { get; set; }
    public int CompletionMinutes { get; set; }
    public double PriorityWeight { get; set; }
    public DateTime? DueDate { get; set; }
    public string AtmStatus { get; set; } = "";
    public DateTime? OutOfServiceSince { get; set; }
}

public sealed class RouteOptimizationResult
{
    public string Scope { get; set; } = "";
    public int? EngineerId { get; set; }
    public List<OptimizedRouteStop> Stops { get; set; } = new();
    public double TotalDistanceKm { get; set; }
    public int TotalTravelMinutes { get; set; }
    public int TotalServiceMinutes { get; set; }
    public int TotalDurationMinutes { get; set; }
    public double ObjectiveValue { get; set; }
    public double BaselineObjectiveValue { get; set; }
    public double ImprovementPercent { get; set; }
    public bool IsGloballyOptimal { get; set; }
    public int ExcludedWithoutCoordinates { get; set; }
    public string OptimizationMethod { get; set; } = "";
    public string ModelDescription { get; set; } = "";
    public string RouteStartPolicy { get; set; } = "";
    public string DistanceModel { get; set; } = "";
}
