# Artwork Portal 2.5.12

## Module and dependency version corrections

This maintenance release fixes version inconsistencies
remaining in Artwork Portal 2.5.11.

### Fixes

- Corrected Docker dependency patch version to 2.5.12.
- Aligned module and .NET assembly versions.
- Updated CSS and JavaScript cache-busting versions.
- Updated version assertions in automated tests.
- Preserved features introduced in 2.5.11.

### Validation

- Successful .NET 10 build.
- 99 .NET tests passed.
- JavaScript tests passed.
- Docker linux/amd64 image built.
- NextPVR.ArtworkPortal/2.5.12 dependency confirmed.
- Artwork Portal 2.5.12 successfully loaded in NextPVR.
- Validation container running without restarts.
- HTTP 302 response confirmed.

### Compatibility

This release preserves existing Artwork Portal 2.5.11
features and settings.

No installation-specific personal configuration is included.
