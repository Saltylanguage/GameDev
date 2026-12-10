using System;
using System.Collections.Generic;
using UnityEngine;

namespace SaltyGame
{
    public static class SpeciesNavigation
    {
        const int CoverSearchSteps = 3;
        const int ExtraStepsToCoveredShore = 2;

        public static bool TryFindNextStep(
            Grid<SpeciesCell> cells,
            Vector2Int start,
            Vector2Int target,
            GridPattern movementPattern,
            GridPattern interactionPattern,
            System.Random random,
            out Vector2Int nextStep)
        {
            if (cells == null)
            {
                throw new ArgumentNullException(nameof(cells));
            }

            if (!cells.IsPlayableCell(start.x, start.y))
            {
                throw new ArgumentOutOfRangeException(nameof(start));
            }

            if (movementPattern == null)
            {
                throw new ArgumentNullException(nameof(movementPattern));
            }

            if (interactionPattern == null)
            {
                throw new ArgumentNullException(nameof(interactionPattern));
            }

            if (random == null)
            {
                throw new ArgumentNullException(nameof(random));
            }

            return FindNextStep(cells, start, target, movementPattern, interactionPattern, random, out nextStep);
        }

        internal static bool TryFindShoreStep(Grid<SpeciesCell> cells, Vector2Int start, GridPattern movementPattern,
            CreatureNeeds needs, bool preferCover, System.Random random, out Vector2Int nextStep) =>
            FindNextStep(cells, start, default, movementPattern, null, random, out nextStep, needs,
                preferCoveredShore: preferCover && needs.HasCover);

        internal static bool TryFindCoverStep(Grid<SpeciesCell> cells, Vector2Int start, GridPattern movementPattern,
            CreatureNeeds needs, System.Random random, out Vector2Int nextStep) =>
            FindNextStep(cells, start, default, movementPattern, null, random, out nextStep, needs, seekCover: true);

        static bool FindNextStep(Grid<SpeciesCell> cells, Vector2Int start, Vector2Int target,
            GridPattern movementPattern, GridPattern interactionPattern, System.Random random,
            out Vector2Int nextStep, CreatureNeeds needs = null, bool seekCover = false, bool preferCoveredShore = false)
        {
            var startIndex = GetIndex(cells, start.x, start.y);
            var previous = new int[checked(cells.Width * cells.Height)];
            var steps = seekCover || preferCoveredShore ? new int[previous.Length] : null;
            Array.Fill(previous, -1);
            previous[startIndex] = startIndex;
            var queue = new Queue<int>();
            queue.Enqueue(startIndex);
            var initialPattern = cells.GetPattern(start.x, start.y, movementPattern);
            var offsetStart = initialPattern.Count == 0 ? 0 : random.Next(initialPattern.Count);
            var nearestShore = preferCoveredShore && needs.IsShore(start.x, start.y, cells.Width) ? startIndex : -1;
            var stepLimit = seekCover ? CoverSearchSteps : nearestShore == startIndex ? ExtraStepsToCoveredShore : int.MaxValue;

            while (queue.Count > 0)
            {
                var currentIndex = queue.Dequeue();
                var currentX = currentIndex % cells.Width;
                var currentY = currentIndex / cells.Width;
                var distance = steps?[currentIndex] ?? 0;
                if (distance > stepLimit) break;
                if (currentIndex != startIndex
                    && (seekCover ? needs.IsCovered(currentX, currentY)
                        : needs != null ? needs.IsShore(currentX, currentY, cells.Width)
                            : IsInInteractionRange(cells, currentX, currentY, target, interactionPattern)))
                {
                    if (!preferCoveredShore || needs.IsCovered(currentX, currentY))
                    {
                        nextStep = ReconstructFirstStep(previous, startIndex, currentIndex, cells.Width);
                        return true;
                    }
                    if (nearestShore < 0)
                    {
                        nearestShore = currentIndex;
                        stepLimit = distance + ExtraStepsToCoveredShore;
                    }
                }

                if (distance >= stepLimit) continue;
                var currentPattern = cells.GetPattern(currentX, currentY, movementPattern);
                for (var offsetIndex = 0; offsetIndex < currentPattern.Count; offsetIndex++)
                {
                    var offset = currentPattern.Offsets[(offsetStart + offsetIndex) % currentPattern.Count];
                    if (!IsStepOffset(offset))
                    {
                        continue;
                    }

                    var nextXResolved = cells.TryResolveOffset(currentX, currentY, offset, out var nextX, out var nextY);
                    if (!nextXResolved)
                    {
                        continue;
                    }

                    var nextIndex = GetIndex(cells, nextX, nextY);
                    var nextCell = cells.GetCell(nextX, nextY);
                    if (previous[nextIndex] >= 0
                        || !nextCell.IsPassable
                        || nextCell.IsCreature
                        || (needs != null && (nextCell.IsMeatResource || nextCell.TerrainId == TerrainIds.Water)))
                    {
                        continue;
                    }

                    previous[nextIndex] = currentIndex;
                    if (steps != null) steps[nextIndex] = distance + 1;
                    queue.Enqueue(nextIndex);
                }
            }

            if (nearestShore >= 0 && nearestShore != startIndex)
            {
                nextStep = ReconstructFirstStep(previous, startIndex, nearestShore, cells.Width);
                return true;
            }
            nextStep = default;
            return false;
        }

        internal static bool IsStepOffset(Vector2Int offset)
        {
            return offset.x >= -1 && offset.x <= 1
                && offset.y >= -1 && offset.y <= 1
                && offset != Vector2Int.zero;
        }

        static bool IsInInteractionRange(Grid<SpeciesCell> cells, int x, int y, Vector2Int target, GridPattern interactionPattern)
        {
            foreach (var offset in cells.GetPattern(x, y, interactionPattern).Offsets)
            {
                var targetXResolved = cells.TryResolveOffset(x, y, offset, out var targetX, out var targetY);
                if (targetXResolved
                    && targetX == target.x && targetY == target.y)
                {
                    return true;
                }
            }

            return false;
        }

        static Vector2Int ReconstructFirstStep(int[] previous, int startIndex, int currentIndex, int width)
        {
            while (previous[currentIndex] != startIndex)
            {
                currentIndex = previous[currentIndex];
            }

            return new Vector2Int(currentIndex % width, currentIndex / width);
        }

        static int GetIndex<T>(Grid<T> grid, int x, int y)
        {
            return x + y * grid.Width;
        }
    }
}
