## What and why
<!-- One or two sentences: what changes and why. -->

## Phase plan
<!-- docs/prompts/NN-name.md – its Status section is up to date. -->

## Checklist
- [ ] Branch name `<type>/<what>` with a prefix from `azure-pipelines.yml` (`feature/ fix/ refactor/ ci/ docs/ chore/ test/`)
- [ ] The branch's **last run is green** (a PR starts no run of its own)
- [ ] Build with 0 warnings; unit tests, integration and browser tests (twice) pass locally
- [ ] New behaviour has tests at the right level (`docs/testing.md`)
- [ ] Docs updated: README / `docs/` / phase plan Status / ADR if a decision changed
- [ ] No secrets, passwords or personal data (code, tests, logs, docs)
- [ ] No applied migration edited; a schema change is expand/contract (`docs/deployment.md`)
- [ ] New Azure resource: its cost is stated, and it is in Bicep
- [ ] After the merge: the run on `main` is green (Build and Deploy_Dev), the local branch is deleted
