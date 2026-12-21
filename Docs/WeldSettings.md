# Global welding settings

`GameData/PartSculptor/WeldSettings.cfg` is read after ModuleManager, once per game session. Restart KSP after changes. Missing settings retain built-in defaults; malformed or repeated values are logged and ignored. If multiple nodes exist, later valid values override earlier values. Prefer patching the existing node.

- `minimumParts` (2): minimum selected and retained connected parts; values below two are invalid.
- `requirePatchedConfigForReStock` (true): require patched configuration when ReStock is installed or its models are detected. Disabling is experimental and does not guarantee model/config compatibility.
- `warnReStock` and `warnFreeIVA` (true): show advisory mod warnings independently of configuration requirements.

Reference part, connectivity, single IVA, model validation and per-session choices remain unchanged. Module-specific policy remains in Rules.cfg.
