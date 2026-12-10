# Event callback smoke (no game required)

```sh
dotnet run --project tools/EventRuntimeSmoke
```

The test compiles the production `DefinedEvent`, `EventExample` and package
validator directly. Fake ports record event state and emulate a few commands;
tests invoke callbacks created by the production event, not a separate example
state machine. This does not validate native game API bindings, event dispatch,
gameplay, or saved games. The deliberate partial-command failure is expected
to generate a log from the production event before the smoke completes.
