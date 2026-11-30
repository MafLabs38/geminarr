# Geminarr: notes for the quality reviewer

- **Spec compliance**: the decisions (`D-xx`) and requirements (`F-xx`) of `docs/SPEC.md`; never consolidating or indexing conversations here, visiting a page other than the assistant's, or keeping the session anywhere but the profile volume.
- **Layers**: Core has no ASP.NET code and no browser code.
- **Browser automation**: every wait has a bound and a reason (no fixed sleeps), a page object or reader per page, selectors in one place, pages and contexts disposed, a failure becomes a named state, never an unbounded retry.
- **Frontend**: design tokens only, server data only through the data hooks, accessibility (roles, labels, status not by colour alone).
- `CancellationToken` passed down, no `async void`, no blocking calls.
