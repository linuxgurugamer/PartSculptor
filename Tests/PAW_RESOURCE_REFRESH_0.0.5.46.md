# Current stock resource PAW regression plan (0.0.5.46)

The three Python test modules with historical suffixes 479, 480 and 481 now
verify the current source contracts, not the removed direct widget patch.
The flight refresh is deferred until an active PAW exists, consumes the dirty
flag, marks the window dirty and asks stock KSP to rebuild it. Editor Update
marks an existing PAW dirty. LateUpdate dispatches editor ship notifications
independently. No production behavior was changed for this release.

## Manual KSP 1.12.5 acceptance tests (not executed by the offline suite)

1. Add a stock FL-T800 in the VAB. Record actual fuel capacities and amounts
   and the stock resource PAW labels. Scale only Y to 2x (default exponents,
   no other scaling mods). Both capacities should double (LF 360 -> 720,
   Ox 440 -> 880). The PartSculptor Capacity summary must agree.
2. Set both fuel amounts to 50% and reset scale to 1x. Verify both maxima
   return to stock and amounts remain at 50%. Repeat with the PAW closed,
   then reopen it. Repeat with undo, symmetry, saved craft and SPH.
3. Scale the tank again, save and launch. Before first opening the PAW, use
   some fuel. On first opening, the stock maxima should match the editor;
   amounts must reflect the actual fuel consumed, not refill. Compare the
   saved vessel RESOURCE entries or inspect live PartResource values.
4. Close and reopen the PAW several times, pin/unpin, switch vessels, and
   quicksave/quickload. Correct maxima and fill fractions must persist.
   Repeat with a stock 1x tank: it should have normal stock controls.
5. With the flight PAW open, run an engine and transfer fuel between tanks.
   Observe that amounts change and maxima remain fixed. Instrument calls to
   RefreshFlightResourceDisplay/MonoUtilities.RefreshPartContextWindow (or
   use a debugger breakpoint) to verify that ordinary consumption and
   transfers do not cause repeated PartSculptor-triggered rebuilds. The
   refresh itself must not emit a resource transfer or change resource amounts.
6. With B9 or MFT installed, repeat with supported resource switchers;
   capacity changes should refresh the display without refilling the tank.

Record the actual maxAmount, amount, displayed maximum and rebuild count for
failures. Reopening after the first refresh relies on KSP's own widget
construction, and exceptions during a refresh are logged rather than retried.
The static tests cannot prove widget rendering, event timing, or stock KSP's
rebuild semantics. See the historical editor and flight PAW manual plans for
additional context.
