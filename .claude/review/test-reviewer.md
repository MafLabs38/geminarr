# Geminarr: notes for the test reviewer

- Read `docs/TESTING.md` first (pyramid, conventions, gates).
- The rules that matter most: masking of secrets, authentication of the page and its live view, the session never in a response or a log; the error paths (expired session, changed page, refused key, server down); boundaries (position, batch size, empty conversation, a turn rewritten after it was sent).
- **Readers against fixtures, not the network**: the web reader is tested against recorded or synthetic pages kept in the repository (with no real conversation, account or identifier); a test that reaches the real product is a manual spike, not part of the suite.
- A fake clock (`FakeTimeProvider`), never a real sleep. Unit tests: `dotnet test --solution src/Geminarr.sln -- --filter-not-trait "Category=Integration" --ignore-exit-code 8`, `yarn test`.
