using Unity.Mathematics;

namespace Flint.Core
{
    /// <content>The layout groups, following the algorithms of Unity's HorizontalOrVerticalLayoutGroup and GridLayoutGroup.</content>
    public sealed partial class UiScreen
    {
        private struct Totals
        {
            public float2 Min;
            public float2 Preferred;
            public float2 Flexible;
        }

        private readonly Totals[] totals;
        // The world length of a design pixel in the frame before.
        private float measuredUnit;

        // What every group needs; children come after their parents, so walking backwards sees them first. The columns of a
        // flexible grid are counted from the width it had in the frame before.
        private void MeasureAll()
        {
            for (var i = nodes.Length - 1; i >= 0; i--)
                if (nodes[i].Group.Kind != UiGroupKind.None)
                    Measure(i);
        }

        private bool Takes(int child) => states[child].Active && !nodes[child].Size.Ignored;

        private bool Arranged(int index)
        {
            var parent = nodes[index].Parent;
            return parent >= 0 && nodes[parent].Group.Kind != UiGroupKind.None && !nodes[index].Size.Ignored;
        }

        // The sizes a node asks for along one axis: what it states, else what its own group needs, else its natural size.
        private void Wanted(int child, int axis, out float min, out float preferred, out float flexible)
        {
            ref readonly var size = ref nodes[child].Size;
            var grouped = nodes[child].Group.Kind != UiGroupKind.None;
            min = size.Min[axis] >= 0 ? size.Min[axis] : grouped ? totals[child].Min[axis] : 0;
            preferred = size.Preferred[axis] >= 0 ? size.Preferred[axis]
                : math.max(grouped ? totals[child].Preferred[axis] : 0, size.Natural[axis]);
            preferred = math.max(preferred, min);
            flexible = size.Flexible[axis] >= 0 ? size.Flexible[axis] : grouped ? totals[child].Flexible[axis] : 0;
        }

        // The sizes of a child inside a horizontal or vertical group.
        private void Sizes(int group, int child, int axis, out float min, out float preferred, out float flexible)
        {
            ref readonly var settings = ref nodes[group].Group;
            if (axis == 0 ? settings.ControlWidth : settings.ControlHeight) Wanted(child, axis, out min, out preferred, out flexible);
            else
            {
                min = preferred = nodes[child].Rect.Size[axis];
                flexible = 0;
            }

            if (axis == 0 ? settings.ExpandWidth : settings.ExpandHeight) flexible = math.max(flexible, 1);
        }

        private int Children(int group)
        {
            var count = 0;
            for (var child = group + 1; child < ends[group]; child = ends[child])
                if (Takes(child))
                    count++;
            return count;
        }

        private void Measure(int group)
        {
            ref readonly var settings = ref nodes[group].Group;
            ref var total = ref totals[group];
            if (settings.Kind == UiGroupKind.Grid)
            {
                var rect = states[group].Rect;
                MeasureGrid(group, measuredUnit > 0 ? (rect.Max.x - rect.Min.x) / measuredUnit : nodes[group].Rect.Size.x);
                return;
            }

            for (var axis = 0; axis < 2; axis++)
            {
                var padding = axis == 0 ? settings.Padding.x + settings.Padding.y : settings.Padding.z + settings.Padding.w;
                var across = (settings.Kind == UiGroupKind.Vertical) == (axis == 0);
                var spacing = settings.Spacing[axis];
                float min = padding, preferred = padding, flexible = 0;
                var any = false;
                for (var child = group + 1; child < ends[group]; child = ends[child])
                {
                    if (!Takes(child)) continue;
                    Sizes(group, child, axis, out var least, out var wanted, out var share);
                    any = true;
                    if (across)
                    {
                        min = math.max(least + padding, min);
                        preferred = math.max(wanted + padding, preferred);
                        flexible = math.max(share, flexible);
                    }
                    else
                    {
                        min += least + spacing;
                        preferred += wanted + spacing;
                        flexible += share;
                    }
                }

                if (!across && any)
                {
                    min -= spacing;
                    preferred -= spacing;
                }

                total.Min[axis] = min;
                total.Preferred[axis] = math.max(min, preferred);
                total.Flexible[axis] = flexible;
            }
        }

        private void MeasureGrid(int group, float width)
        {
            ref readonly var settings = ref nodes[group].Group;
            ref var total = ref totals[group];
            var count = Children(group);
            var padding = new float2(settings.Padding.x + settings.Padding.y, settings.Padding.z + settings.Padding.w);
            var step = settings.Cell + settings.Spacing;
            int least, columns, rows;
            if (settings.Constraint == UiGridConstraint.Columns)
            {
                least = columns = settings.Count;
                rows = (int)math.ceil(count / (float)settings.Count - 0.001f);
            }
            else if (settings.Constraint == UiGridConstraint.Rows)
            {
                least = columns = (int)math.ceil(count / (float)settings.Count - 0.001f);
                rows = settings.Count;
            }
            else
            {
                least = 1;
                columns = (int)math.ceil(math.sqrt(count));
                var fit = math.max(1, (int)math.floor((width - padding.x + settings.Spacing.x + 0.001f) / step.x));
                rows = (int)math.ceil(count / (float)fit);
            }

            var height = padding.y + step.y * rows - settings.Spacing.y;
            total.Min = new float2(padding.x + step.x * least - settings.Spacing.x, height);
            total.Preferred = new float2(padding.x + step.x * columns - settings.Spacing.x, height);
            total.Flexible = -1;
        }

        // A content size fitter: the rectangle takes the size its group needs, around its pivot.
        private Rect2D Fit(int index, Rect2D rect, float unit)
        {
            ref readonly var node = ref nodes[index];
            if (!node.FitWidth && !node.FitHeight) return rect;
            var pivot = node.Rect.Pivot;
            if (node.FitWidth) rect = Resize(rect, 0, pivot.x, totals[index].Preferred.x * unit);
            if (!node.FitHeight) return rect;
            // The rows of a flexible grid depend on the width it has just been given.
            if (node.Group.Kind == UiGroupKind.Grid) MeasureGrid(index, (rect.Max.x - rect.Min.x) / unit);
            return Resize(rect, 1, pivot.y, totals[index].Preferred.y * unit);
        }

        private static Rect2D Resize(Rect2D rect, int axis, float pivot, float length)
        {
            float2 min = rect.Min, max = rect.Max;
            var held = math.lerp(min[axis], max[axis], pivot);
            min[axis] = held - pivot * length;
            max[axis] = min[axis] + length;
            return new Rect2D(min, max);
        }

        private void Arrange(int group, float unit)
        {
            if (nodes[group].Group.Kind == UiGroupKind.Grid) ArrangeGrid(group, unit);
            else
            {
                ArrangeAxis(group, 0, unit);
                ArrangeAxis(group, 1, unit);
            }

            for (var child = group + 1; child < ends[group]; child = ends[child])
                if (Takes(child) && (nodes[child].FitWidth || nodes[child].FitHeight))
                    states[child].Rect = Fit(child, states[child].Rect, unit);
        }

        // Positions are measured from the left and from the top, as the layout groups do.
        private void Put(int child, int axis, float position, float length, in Rect2D parent, float unit)
        {
            ref var rect = ref states[child].Rect;
            if (axis == 0)
            {
                rect.Min.x = parent.Min.x + position * unit;
                rect.Max.x = rect.Min.x + length * unit;
            }
            else
            {
                rect.Max.y = parent.Max.y - position * unit;
                rect.Min.y = rect.Max.y - length * unit;
            }
        }

        private float Start(in UiGroup settings, int axis, float room, float required)
        {
            var padding = axis == 0 ? settings.Padding.x + settings.Padding.y : settings.Padding.z + settings.Padding.w;
            var align = axis == 0 ? (int)settings.Alignment % 3 * 0.5f : (int)settings.Alignment / 3 * 0.5f;
            return (axis == 0 ? settings.Padding.x : settings.Padding.z) + (room - required - padding) * align;
        }

        private void ArrangeAxis(int group, int axis, float unit)
        {
            ref readonly var settings = ref nodes[group].Group;
            var parent = states[group].Rect;
            var room = (parent.Max[axis] - parent.Min[axis]) / unit;
            var control = axis == 0 ? settings.ControlWidth : settings.ControlHeight;
            var align = axis == 0 ? (int)settings.Alignment % 3 * 0.5f : (int)settings.Alignment / 3 * 0.5f;
            var padding = axis == 0 ? settings.Padding.x + settings.Padding.y : settings.Padding.z + settings.Padding.w;
            ref readonly var total = ref totals[group];
            if ((settings.Kind == UiGroupKind.Vertical) == (axis == 0))
            {
                for (var child = group + 1; child < ends[group]; child = ends[child])
                {
                    if (!Takes(child)) continue;
                    Sizes(group, child, axis, out var least, out var wanted, out var share);
                    var required = math.max(least, math.min(room - padding, share > 0 ? room : wanted));
                    var start = Start(settings, axis, room, required);
                    if (control) Put(child, axis, start, required, parent, unit);
                    else
                    {
                        var own = nodes[child].Rect.Size[axis];
                        Put(child, axis, start + (required - own) * align, own, parent, unit);
                    }
                }

                return;
            }

            var position = axis == 0 ? settings.Padding.x : settings.Padding.z;
            var surplus = room - total.Preferred[axis];
            var perShare = 0f;
            if (surplus > 0)
            {
                if (total.Flexible[axis] == 0) position = Start(settings, axis, room, total.Preferred[axis] - padding);
                else if (total.Flexible[axis] > 0) perShare = surplus / total.Flexible[axis];
            }

            var blend = total.Min[axis] != total.Preferred[axis]
                ? math.saturate((room - total.Min[axis]) / (total.Preferred[axis] - total.Min[axis]))
                : 0;
            for (var child = group + 1; child < ends[group]; child = ends[child])
            {
                if (!Takes(child)) continue;
                Sizes(group, child, axis, out var least, out var wanted, out var share);
                var length = math.lerp(least, wanted, blend) + share * perShare;
                if (control) Put(child, axis, position, length, parent, unit);
                else
                {
                    var own = nodes[child].Rect.Size[axis];
                    Put(child, axis, position + (length - own) * align, own, parent, unit);
                }

                position += length + settings.Spacing[axis];
            }
        }

        private void ArrangeGrid(int group, float unit)
        {
            ref readonly var settings = ref nodes[group].Group;
            var parent = states[group].Rect;
            var size = (parent.Max - parent.Min) / unit;
            var count = Children(group);
            if (count == 0) return;
            int across = 1, down = 1;
            var step = settings.Cell + settings.Spacing;
            if (settings.Constraint == UiGridConstraint.Columns)
            {
                across = settings.Count;
                if (count > across) down = (count + across - 1) / across;
            }
            else if (settings.Constraint == UiGridConstraint.Rows)
            {
                down = settings.Count;
                if (count > down) across = (count + down - 1) / down;
            }
            else
            {
                across = step.x <= 0 ? count
                    : math.max(1, (int)math.floor((size.x - settings.Padding.x - settings.Padding.y + settings.Spacing.x + 0.001f) / step.x));
                down = step.y <= 0 ? count
                    : math.max(1, (int)math.floor((size.y - settings.Padding.z - settings.Padding.w + settings.Spacing.y + 0.001f) / step.y));
            }

            var columns = math.clamp(across, 1, count);
            var rows = settings.Constraint == UiGridConstraint.Rows ? math.min(down, count) : math.clamp(down, 1, (count + across - 1) / across);
            var required = new int2(columns, rows) * settings.Cell + (new int2(columns, rows) - 1) * settings.Spacing;
            var start = new float2(Start(settings, 0, size.x, required.x), Start(settings, 1, size.y, required.y));
            // With a fixed number of rows Unity moves the last cells down, so that all rows are used.
            var moved = 0;
            if (settings.Constraint == UiGridConstraint.Rows && count > settings.Count && (count + across - 1) / across < settings.Count)
            {
                moved = settings.Count - (count + across - 1) / across;
                moved += (int)math.floor(moved / ((float)across - 1));
                if (count % across == 1) moved += 1;
            }

            var index = 0;
            for (var child = group + 1; child < ends[group]; child = ends[child])
            {
                if (!Takes(child)) continue;
                var cell = settings.Constraint == UiGridConstraint.Rows && count - index <= moved
                    ? new int2(0, settings.Count - (count - index))
                    : new int2(index % across, index / across);
                Put(child, 0, start.x + step.x * cell.x, settings.Cell.x, parent, unit);
                Put(child, 1, start.y + step.y * cell.y, settings.Cell.y, parent, unit);
                index++;
            }
        }
    }
}
