# Diagnostics

Build-time problems appear as `file(line,col): error STROP0xx`. Strop reports all graph problems together, before any loader runs.

| Code | Meaning | Fix |
| --- | --- | --- |
| `STROP001` | The prebuild step failed unexpectedly. | Read the message. Check that `Data/**/*.cs` compiles on its own. |
| `STROP010` | Unknown dependency. Strop suggests a close name (group datasets are named `Posts.Tags`). | Declare that dataset, fix the name, or remove the dependency. |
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
| `STROP054` | A generated name clashes with a type in the same namespace. This includes `<Item>Groups` and `<Dataset>Collection` for datasets with groups. | Rename the dataset, the item type or the other type. |
| `STROP060` | A grouping attribute does not match its property type, or the property cannot be read. The message names the attribute to use. | `[GroupBy]` for text, `[GroupByDate]` for dates, `[GroupByFlag]` for `bool`, `[GroupBy<TGrouper>]` for anything else. |
| `STROP061` | Two groups with the same name on one dataset, or an empty group name. | Rename one. |
| `STROP062` | The parent of a group is ambiguous (the item type is in several datasets), `Source` names no matching dataset, or the parent is not a list. | Set `Source = "..."`, or make the parent a list. |
| `STROP063` | The group `Key` member is missing. Without `Key`, the item needs `Slug` or `Id`. | Add the member, or set `Key`. |
| `STROP064` | Key values are empty or duplicated in the parent dataset. | Make keys unique. |
| `STROP065` | The group `TypeName` is invalid, is also the name of its container, or repeats within the container. | Set another `TypeName`. |
| `STROP066` | A group `OrderBy` names a member other than `Text`, `Slug`, `Value` or `Count`. | Fix the `OrderBy`. |
| `STROP067` | An invalid option: a `Format` that is not a date format, or `[GroupByFlag]` texts with the same slug. | Fix the value. |
| `STROP068` | The grouper type is abstract, generic, or does not implement `IGrouper<TValue, TGroupValue>`. | Use a concrete class that implements it. |
| `STROP069` | The grouper's `TValue` does not fit the property type or its element type. | Match them. |
| `STROP070` | A grouper returned an empty `Text`. | Return text for every key. |
| `STROP071` | A custom grouper returned two different values with the same slug. Slugs are compared case-insensitively, like routes, so `Foo` and `foo` count as the same. | Give them different slugs. |
| `STROP072` | A grouper could not be created (a service nobody registered) or threw. | Register the service in `IStropDataStartup`, or fix the exception. |
| `STROP074` | A type used in `Data/` code could not be resolved. Usually a grouper declared outside `Data/`. | Move the type under `Data/`. |
| `STROP075` | A group name collides with `Count`, `Item`, `GetEnumerator`, an `object` member, or the collection type name. | Choose another group name. |
| `STROP076` | A member's grouping attribute is declared in more than one place: on the property and a constructor parameter, or with different options on several constructors, or two grouping attributes. The message names the conflicting declarations. | Declare it once, or make repeated declarations identical. |
| `STROP077` | Warning: text values of a `[GroupBy]` group have different spellings with the same slug (`Node.js`, `Node js`) and were merged into one group. | Use one spelling. |
| `STROP078` | The same conflict for `[StropReference]`: declared on both the property and a constructor parameter, or differently on several constructors. | Declare it once, or make repeated declarations identical. |

Dataset names become property names. `my-data` becomes `my_data`, and C# keywords get an `@` prefix.
