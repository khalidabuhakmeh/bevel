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
| `BEVEL074` | A type used in `Data/` code could not be resolved. Usually a grouper or processor declared outside `Data/`. | Move the type under `Data/`. |
| `BEVEL075` | A group name collides with `Count`, `Item`, `GetEnumerator`, an `object` member, or the collection type name. | Choose another group name. |
| `BEVEL076` | A member's grouping attribute is declared in more than one place: on the property and a constructor parameter, or with different options on several constructors, or two grouping attributes. The message names the conflicting declarations. `[Process]` follows the same rule. | Declare it once, or make repeated declarations identical. |
| `BEVEL077` | Warning: text values of a `[GroupBy]` group have different spellings with the same slug (`Node.js`, `Node js`) and were merged into one group. | Use one spelling. |
| `BEVEL078` | The same conflict for `[Reference]` (and member-level `[Process]`): declared on both the property and a constructor parameter, or differently on several constructors. | Declare it once, or make repeated declarations identical. |
| `BEVEL079` | Two items of a list dataset have the same value in a `[Unique]` member (ignoring case with `IgnoreCase = true`). Example: `Dataset 'Posts': 'Slug' value 'intro' is used by 'a.md' and 'guides/intro/index.md'.` | Rename one, or set `slug:` in the front matter. |
| `BEVEL080` | A Markdown record declares `Html`, `Excerpt`, `WordCount`, `ReadingMinutes` or `Headings`, and the front matter does not supply it. Bevel no longer renders Markdown. | Remove the member and render `RawMarkdown` in a component, or compute it with `[Process<TProcessor>(nameof(RawMarkdown))]` or a record-level `[Process<TProcessor>]`. |
| `BEVEL081` | A processor's source member does not exist or is not a public readable property, or the processed member is not a public property. Example: `source member 'Body' does not exist on 'BlogPost'`. | Fix the name in `nameof(...)`. |
| `BEVEL082` | A processor's source is itself processed, or is the member itself. Processors cannot be chained. | Process the member from a member that is not processed. |
| `BEVEL083` | The processor type is abstract or generic, or does not implement `IProcessor<TSource, TResult>` (member) or `IProcessor<TItem>` (record) exactly once. | Use a concrete class that implements it once. |
| `BEVEL084` | Type mismatch. The source member is not assignable to `TSource`, the result is not assignable to the member, or a record processor's `TItem` is not the item type. | Match the types. |
| `BEVEL085` | A processor threw, or a record processor returned `null` (or a `ProcessResult` holding `null`). The message names the dataset, the item (`Slug` or `Id`), the member, the processor and the inner message. | Fix the processor. Return the item. |
| `BEVEL086` | A processor could not be created (usually a service nobody registered). | Register the service in `IBevelDataStartup`. |
| `BEVEL087` | A member-level `[Process<T>]` has no source, or a record-level one has a source. | `[Process<T>(nameof(Source))]` on a member, plain `[Process<T>]` on the item type. |
| `BEVEL088` | A member has both `[Reference]` and `[Process]`. The reference resolves first, so the processor would overwrite it. | Use `[Reference]` on one member and `[Process]` on another. |
| `BEVEL089` | Warning: two string values of a `[Unique]` member (without `IgnoreCase`) differ only by case. Example: `Dataset 'Posts': 'Slug' values 'Intro' ('a.md') and 'intro' ('b.md') differ only by case. They are unique, but if they are used in file names or URLs they can overwrite each other on case-insensitive file systems (Windows, macOS by default). Use [Unique(IgnoreCase = true)] to make this an error.` | Make the values differ by more than case, or use `[Unique(IgnoreCase = true)]`. |
| `BEVEL090` | `[Unique]` on a dataset that loads a single object, or on a member that is not a public property. | Use it on list datasets and properties. |
| `BEVEL091` | `[Unique(IgnoreCase = true)]` on a member that is not a string. | Remove `IgnoreCase`. |
| `BEVEL092` | A required member is missing (or null) in a dataset item. Example: `Dataset 'Posts': 'hello.md': 'Title' is required but missing. Add 'title:' to the data, give the parameter a default value, or make it nullable (string?).` All missing members of the item are listed. When the type has a record processor, the check runs after processors instead, for non-nullable reference members: `Dataset 'Posts': 'hello.md': 'Body' is still null after processors run. Set it in the processor, give it a default value, or make it nullable (for example string?).` | Add the value, give the parameter a default, make the member nullable, or set it in the processor. |
| `BEVEL093` | A record processor removed the item of a single-object dataset. Example: `Dataset 'Home': 'home.md': processor 'DropDrafts' removed the item, but 'home.md' loads a single Page. ...` | Only list datasets can have items removed. Do not remove here. |
| `BEVEL094` | A `[Reference]` points at the dataset that owns the item type. Example: `Dataset 'Posts': [Reference("Posts")] on 'BlogPost.Related' points at its own dataset. Bevel does not resolve references within one dataset, ... Store the keys instead (for example 'string[] RelatedSlugs') and look the items up when the page renders, for example: Data.Posts.Where(p => blogPost.RelatedSlugs.Contains(p.Slug)). ...` | Store the keys in a member and look the items up in the Razor component. Mark the key `[Unique]`. See [References](reference.md#references). |
| `BEVEL095` | Two datasets would be embedded under the same resource name (names are `Bevel.Data.<Namespace>.<Dataset>.<hash>.json`, so this needs a hash collision). Example: `Datasets 'A' and 'B' would both be stored as the resource '...'. Rename one of them.` | Rename one of the datasets. |

A missing `[Reference]` target has no code. The message is `Dataset 'Links': 'x': reference 'Post' to dataset 'Posts' has no item with Slug 'my-draft'.` When a record processor removed that item, it ends with `: key 'my-draft' was removed by processor 'DropDrafts'.` instead.

Dataset names become property names. `my-data` becomes `my_data`, and C# keywords get an `@` prefix.
