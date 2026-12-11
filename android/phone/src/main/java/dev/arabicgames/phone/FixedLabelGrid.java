// SPDX-License-Identifier: AGPL-3.0-only
package dev.arabicgames.phone;

/** Predict positions only when enough recognized labels agree on the same fixed grid. */
final class FixedLabelGrid {
    private final double first;
    private final double step;

    private FixedLabelGrid(double first, double step) {
        this.first = first;
        this.step = step;
    }

    double center(int index) { return first + step * index; }

    static FixedLabelGrid identify(float[] positions, double minStep, double maxStep) {
        int first = -1, last = -1, matches = 0;
        for (int i = 0; i < positions.length; i++) {
            if (!Float.isFinite(positions[i])) continue;
            if (first < 0) first = i;
            last = i;
            matches++;
        }
        if (matches < 3 || last - first < 2) return null;
        double step = (positions[last] - positions[first]) / (last - first);
        if (step < minStep || step > maxStep) return null;
        FixedLabelGrid grid = new FixedLabelGrid(positions[first] - step * first, step);
        for (int i = first + 1; i < last; i++) {
            if (Float.isFinite(positions[i]) && Math.abs(positions[i] - grid.center(i)) > step * .14) return null;
        }
        return grid;
    }
}
