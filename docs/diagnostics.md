# Diagnostics

Build-time problems appear as `file(line,col): error BEVEL0xx`. Bevel reports all graph problems together, before any loader runs.

| Code | Meaning | Fix |
| --- | --- | --- |
| `BEVEL001` | The prebuild step failed unexpectedly. | Read the message. Check that `Data/**/*.cs` compiles on its own. |
| `BEVEL010` | Unknown dependency. Bevel suggests a close name (group datasets are named `Posts.Tags`). | Declare that dataset, fix the name, or remove the dependency. |
| `BEVEL011` | Cycle between datasets. The error lists each cycle (`Posts -> Tags -> Posts`). | Move shared data into a third dataset, flip a dependency, merge the loaders, or compute the value in the Razor component. |
| `BEVEL012` | Two datasets have the same name. | Rename one, or use `[DataSet("Name")]`. |
| `BEVEL013` | Invalid `[Reference]`: missing `Key` member, or the target is not a list. | Fix `Key`, or reference a list dataset. |
| `BEVEL020` | Warning: an explicit `Order` is lower than the `Order` of a dataset it depends on. | Remove the hint. Dependencies win. |
| `BEVEL030` | `bevel.json` declares `routePattern` or `routeKey`. | Remove them. Routes belong in `MapStatic`. |
| `BEVEL040` | More than one `IBevelDataStartup`. | Keep one per project. |
| `BEVEL041` | The startup class has no public parameterless constructor. | Add one. |
| `BEVEL042` | The startup threw. | Fix the exception in `ConfigureServices`. |
| `BEVEL043` | A loader needs a service nobody registered. | Register it in the startup's shared method. |
| `BEVEL044` | A loader could not be constructed. | Check its constructor and dependencies. |
| `BEVEL050` | A dataset lost data in a serialize round trip (private setters, interface-typed members, missing constructor parameters). | Use public `get`/`init` members, constructor parameters, and concrete types (or `[JsonDerivedType]`). |
| `BEVEL051` | The data graph has a cycle in its values. | Remove the cycle. |
| `BEVEL052` | A `[Reference]` member cannot be stored as a key (value type, unsupported collection). | Use a reference type or a supported collection. |
| `BEVEL053` | Two datasets map to the same C# property name, or one clashes with the generated type or an `object` member. | Rename one dataset. |
| `BEVEL054` | A generated name clashes with a type in the same namespace. This includes `<Item>Groups` and `<Dataset>Collection` for datasets with groups. | Rename the dataset, the item type or the other type. |
| `BEVEL060` | A grouping attribute does not match its property type, or the property cannot be read. The message names the attribute to use. | `[GroupBy]` for text, `[GroupByDate]` for dates, `[GroupByFlag]` for `bool`, `[GroupBy<TGrouper>]` for anything else. |
| `BEVEL061` | Two groups with the same name on one dataset, or an empty group name. | Rename one. |
| `BEVEL062` | The parent of a group is ambiguous (the item type is in several datasets), `Source` names no matching dataset, or the parent is not a list. | Set `Source = "..."`, or make the parent a list. |
| `BEVEL063` | The group `Key` member is missing. Without `Key`, the item needs `Slug` or `Id`. | Add the member, or set `Key`. |
| `BEVEL064` | Key values are empty or duplicated in the parent dataset. | Make keys unique. |
| `BEVEL065` | The group `TypeName` is invalid, is also the name of its container, or repeats within the container. | Set another `TypeName`. |
| `BEVEL066` | A group `OrderBy` names a member other than `Text`, `Slug`, `Value` or `Count`. | Fix the `OrderBy`. |
| `BEVEL067` | An invalid option: a `Format` that is not a date format, or `[GroupByFlag]` texts with the same slug. | Fix the value. |
| `BEVEL068` | The grouper type is abstract, generic, or does not implement `IGrouper<TValue, TGroupValue>`. | Use a concrete class that implements it. |
| `BEVEL069` | The grouper's `TValue` does not fit the property type or its element type. | Match them. |
| `BEVEL070` | A grouper returned an empty `Text`. | Return text for every key. |
| `BEVEL071` | A custom grouper returned two different values with the same slug. Slugs are compared case-insensitively, like routes, so `Foo` and `foo` count as the same. | Give them different slugs. |
| `BEVEL072` | A grouper could not be created (a service nobody registered) or threw. | Register the service in `IBevelDataStartup`, or fix the exception. |
| `BEVEL074` | A type used in `Data/` code could not be resolved. Usually a grouper declared outside `Data/`. | Move the type under `Data/`. |
| `BEVEL075` | A group name collides with `Count`, `Item`, `GetEnumerator`, an `object` member, or the collection type name. | Choose another group name. |
| `BEVEL076` | A member's grouping attribute is declared in more than one place: on the property and a constructor parameter, or with different options on several constructors, or two grouping attributes. The message names the conflicting declarations. | Declare it once, or make repeated declarations identical. |
| `BEVEL077` | Warning: text values of a `[GroupBy]` group have different spellings with the same slug (`Node.js`, `Node js`) and were merged into one group. | Use one spelling. |
| `BEVEL078` | The same conflict for `[Reference]`: declared on both the property and a constructor parameter, or differently on several constructors. | Declare it once, or make repeated declarations identical. |

Dataset names become property names. `my-data` becomes `my_data`, and C# keywords get an `@` prefix.
