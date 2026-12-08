# Identical engines and combined heat production

1. Weld a tank and two identical engines with `heatProduction = 200`. Preview must contain one matching propulsion definition with `heatProduction = 400` and double the configured thrust. Repeat with three engines (600). Check unchanged ISP, propellant ratios, effects and transform bindings.
2. Weld a tank and two different engine part types. The selection must display a mixed-engine error and disable Preview config and Export welded part. Repeat with Select all, Select branch, both config sources, and the static snapshot toggle. Deselect one engine; preview/export must become available after acknowledging the ordinary warning.
3. Test same internal engine part with different live maximum/minimum thrust or heat production; it must be rejected. Cosmetic variants alone are allowed. Test ordinary non-engine weld and one engine plus non-engine parts; no restriction or heat multiplication.
4. Test omitted heatProduction on identical engines with resolvable matching live modules; confirm summed live values. Ambiguous or invalid heat values and overflow must block merging. Test engines with multiple configured modes; each corresponding definition sums heat independently.
5. Restart KSP, inspect generated config and confirm engine operation and thermal behavior. Actual temperatures also depend on the combined part's thermal properties.
