# Contributing to NextPVR Artwork Portal

## Release documentation policy

All future releases must follow these rules.

### Release notes

- Store all release notes in `docs/release-notes/`.
- Use the naming convention:
  - `RELEASE-NOTES-X.Y.Z.en.md`
  - `RELEASE-NOTES-X.Y.Z.fr.md`
- Preserve previous release notes and their history.
- Do not place new release notes in the repository root.

### README What's New

- `README.md` must display exactly the five latest versions.
- `README.fr.md` must display exactly the five latest versions.
- When adding a release, add the newest version and remove the oldest
  What's New section from both READMEs.
- Keep the complete release history in `CHANGELOG.md`.
- Link each displayed version to its release notes using valid Markdown links.

### Release packaging

- Include the current release notes in the distribution ZIP.
- Preserve the `docs/release-notes/` directory structure.
- Verify that all documentation links resolve.
- Never include personal paths, IP addresses, credentials or
  installation-specific configuration in public release assets.

### Validation

Before publishing a release:

1. Verify the centralized module version.
2. Run the automated .NET tests.
3. Validate JavaScript syntax.
4. Verify the five-version README policy.
5. Verify all release-note links.
6. Validate the release archive and SHA-256 checksums.
7. Test deployment changes in an isolated environment before production.
