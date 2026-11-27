# Diagnostics

Build-time problems appear as `file(line,col): error STROP0xx`. Strop reports all graph problems together, before any loader runs.

| Code | Meaning | Fix |
| --- | --- | --- |
| `STROP001` | The prebuild step failed unexpectedly. | Read the message. Check that `Data/**/*.cs` compiles on its own. |
| `STROP010` | Unknown dependency. Strop suggests a close name. | Declare that dataset, fix the name, or remove the dependency. |
| `STROP011` | Cycle between datasets. The error lists each cycle (`Posts -> Tags -> Posts`). | Move shared data into a third dataset, flip a dependency, merge the loaders, or compute the value in the Razor component. |
| `STROP012` | Two datasets have the same name. | Rename one, or use `[StropDataSet("Name")]`. |
| `STROP013` | Invalid `[StropReference]`: missing `Key` member, or the target is not a list. | Fix `Key`, or reference a list dataset. |
| `STROP020` | Warning: an explicit `Order` is lower than the `Order` of a dataset it depends on. | Remove the hint. Dependencies win. |
| `STROP030` | `strop.json` declares `routePattern` or `routeKey`. | Remove them. Routes belong in `MapStatic`. |
| `STROP040` | More than one `IStropDataStartup`. | Keep one per project. |
| `STROP041` | The startup class has no public parameterless constructor. | Add one. |
| `STROP042` | The startup threw. | Fix the exception in `ConfigureServices`. |
| `STROP043` | A loader needs a service nobody registered. | Register it in the startup's shared method. |
| `STROP044` | A loader could not be constructed. | Check its constructor and dependencies. |
| `STROP050` | A dataset lost data in a serialize round trip (private setters, interface-typed members, missing constructor parameters). | Use public `get`/`init` members, constructor parameters, and concrete types (or `[JsonDerivedType]`). |
| `STROP051` | The data graph has a cycle in its values. | Remove the cycle. |
| `STROP052` | A `[StropReference]` member cannot be stored as a key (value type, unsupported collection). | Use a reference type or a supported collection. |
| `STROP053` | Two datasets map to the same C# property name, or one clashes with the generated type or an `object` member. | Rename one dataset. |
| `STROP054` | A generated name clashes with a dataset type in the same namespace. | Rename the dataset or the type. |

Dataset names become property names. `my-data` becomes `my_data`, and C# keywords get an `@` prefix.
