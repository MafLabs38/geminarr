# Geminarr: notes for the architecture reviewer

- **Philosophy (D-01, D-02, D-06)**: Geminarr brings the history of an assistant's web product into Mnemarr; it does not remember (Mnemarr's job), does not summarise or consolidate, and does not describe or act on the fleet (Portarr, Orchestrarr). It talks to Mnemarr only through its public API.
- **Source and sink are swappable (D-02, D-15)**: a reader (the web session, later another product) produces turns; the sink (Mnemarr's ingest API) takes them. A second product must fit without rewriting the pipeline.
- ***arr patterns and API first**: every capability under `/api/v1`, the UI a consumer of it; one container; settings as configuration (`GEMINARR__*` and the settings API); a health page with reason codes. Selectors and endpoints of a web product that changes without notice live in one place, versioned.
- **The session is the most sensitive asset (SPEC §7.1 and §11)**, and **failure modes are states, not silences (D-11)**: an expired session, a changed page, a rate limit and a refused key each have a named state, a reason code and a signal to Mnemarr; never an unbounded retry, never a lost turn.
- **Layers**: Core has no ASP.NET or browser code; the browser automation is behind an interface in its own project. A change to deployment keeps `deploy/` in step.
