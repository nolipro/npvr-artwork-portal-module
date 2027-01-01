# Artwork Portal 2.5.14

## Updater compatibility fix

This maintenance release fixes the version detection in
`scripts/update-stack.sh` following centralized version management.

### Fixes

- Resolve the effective module version using MSBuild.
- Prevent literal `$(ArtworkPortalVersion)` values in Docker image tags.
- Validate the resolved three-component version.
- Preserve existing Docker Compose update workflows.
- Keep Artwork Portal 2.5.13 features and settings unchanged.

### Validation

- Successful .NET 10 Release build.
- 102 automated .NET tests passed.
- Version verification script passed.
- Updater dry-run correctly resolved the module version and image tag.
- Existing NextPVR base image can be preserved using `--no-pull`.

### Compatibility

This release preserves the features introduced in Artwork Portal 2.5.13.

No production update is performed automatically.
No installation-specific personal configuration is included.
