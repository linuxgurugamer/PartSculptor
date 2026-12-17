# RCS transform isolation

Runtime test with KSP 1.12:

1. Attach two identical multi-nozzle RCS blocks to a tank at different rotations.
   Weld all three with functionality enabled. In Preview config, verify the two
   RCS definitions have different `thrusterTransformName` values. Inspect the
   exported MU: each name should occur once per active nozzle from its own block,
   with the original orientation and placement. Do not combine their thrust values.
2. Repeat with ModuleRCS and ModuleRCSFX, and two identical RCSFX blocks. In the
   latter case, verify each runningEffectName points to its own group in EFFECTS.
   Check that its emitter transforms belong to that block only. Other identical
   groups should still be shared. Test translation, rotation, and the nozzle effects in flight.
3. Test a part containing several RCS modules. For modules using different nozzle
   names, each retains its own group; modules intentionally sharing a nozzle group
   get coincident named transforms and retain the original nozzle positions.
   Check that separate running effects point to their respective nozzle groups.
4. Test a source with an omitted thrusterTransformName value: its live default
   should resolve when the source's matching module can be identified.
5. In Advanced Modules, ignore one RCS instance and weld. Only the remaining
   modules should appear in the result. Repeat using the grouped ignore choice
   and with functionality disabled. An edited preview that changes a retained
   RCS thruster group should be rejected.
6. Weld an ordinary identical-engine cluster without RCS to check that ordinary
   engine consolidation remains unchanged. Test in RCS Build Aid as well.

7. In flight, hold translation in each direction for at least one second.
   Check KSP.log for [weld-rcs] entries. Match each instance to its nozzle
   count and running effect, then check for observed nonzero force. Missing
   force messages alone are inconclusive if forceField is false or a pulse
   is shorter than the sampling interval. Compare motion and propellant use
   with the original craft. Repeat after reversing the RCS source order.
