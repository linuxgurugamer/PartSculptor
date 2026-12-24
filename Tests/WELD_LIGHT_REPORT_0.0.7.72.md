# Stock light material bindings and animation omission reporting

## Reproduction

The 0.0.7.71 log for spotLight1 showed:

    No matching authored light clip 'LightAnimation'. LightAnimation: Unsupported or invalid curve ':_EmissiveColor.r'.

The original model uses a material binding property without the optional
`material.` prefix. The new reader validates the shader name and component
with or without the prefix, but passes the original authored spelling and
binding type through to the MU writer. Missing-type legacy records recognize
bare underscore-prefixed shader properties too. No native light sampling is
enabled.

## Manual regression

1. Weld a reference part with two spotLight1 modules. Check each generated
   ModuleLight for a nonempty, unique animationName if all its curves are
   supported. Verify the on/off and fade behavior and emissive appearance
   of each light after inserting the welded part.
2. If another curve is rejected, check Preview Weld Report. The individual
   source module should include its source and patched animationName, planned
   output name, resolved clip, precise omission reason, and whether the
   non-animation fallback was used. The curve rejection includes its type,
   property, and (where resolved) target name.
3. Repeat with warnModuleNotices disabled and with the light rule's warn
   disabled; report details must remain available.
4. Set the light rule's option.allowMissingAnimationFallback=false and use a
   genuinely unsupported clip. The weld must be blocked, and the omitted
   clip and its reason should still appear under that source module.
5. Check an empty RCS animation and a generic animation affecting only an
   inactive variant. Their individual module entries must report why they
   were omitted without affecting the established export rules.

The standalone MU reader tests exercise both material property spellings,
including the exact bare property from this report, and legacy missing-type
records:

    dotnet run --project Tests/MuAnimationReaderTests
