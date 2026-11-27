# Changelog

## Unreleased

### Added

- Grouping attributes that turn a property of a dataset item into a dataset of groups: `[GroupBy]` for text, `[GroupByDate]` for dates, `[GroupByFlag]` for `bool`, and `[GroupBy<TGrouper>]` for any type through an `IGrouper<TValue, TGroupValue>`. See [Groups](docs/reference.md#groups).
- Diagnostics `STROP060` to `STROP078` for groups, and `STROP077` as a warning when text spellings with the same slug are merged.

### Fixed

- Prebuild honours the project's global usings, `LangVersion`, `Nullable` and `DefineConstants` when it compiles `Data/**/*.cs`. Types from the SDK's implicit usings (`IServiceCollection`, `IConfiguration`) work in Data code without a `using` directive, and `#if` blocks match the real build. Static and alias usings are supported. A using whose namespace prebuild cannot resolve (for example one declared outside `Data/`) is skipped and logged instead of failing the build.

### Changed

- A dataset that has groups is typed as `<Dataset>Collection` on `ISiteData`, for example `PostsCollection`. It is still an `IReadOnlyList<T>` and adds one property per group: `data.Posts.Tags`.
- Group datasets are named `<Parent>.<Group>` in the data graph. A loader that needs one writes `[DependsOn("Posts.Tags")]` and `context.Get<IReadOnlyList<Group<BlogPost>>>("Posts.Tags")`.
- `[Reference]` and grouping attributes on a positional record are found on every public constructor, not only when there is no parameterless one. An attribute declared both on a property and a constructor parameter now fails the build.

### Breaking

- Attributes you put on your data types drop the `Strop` prefix, like `[GroupBy]`: `[StropDataSource]` is now `[DataSource]`, `[StropReference]` is `[Reference]`, `[StropDependsOn]` is `[DependsOn]`, `[StropOrder]` is `[LoadOrder]`, `[StropDataSet]` is `[DataSet]`, `[StropModel]` is `[Model]` and `[StropNoLayout]` is `[NoLayout]`. The `Order` property on `[DataSource]` is now `LoadOrder`. Rename them in your code.
- `StropSlug.Slugify` spells out `#`, `+` and `&` as `sharp`, `plus` and `and`. `C#` was `c` and is now `c-sharp`. Slugs built with it can change, and so can URLs that use them. Update links or add redirects. Markdown file-name slugs are unaffected. See [Slugs](docs/reference.md#slugs).
