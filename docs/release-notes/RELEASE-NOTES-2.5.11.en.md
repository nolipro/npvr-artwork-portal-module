# Artwork Portal 2.5.11

## Automatic XMLTV import

This release adds automatic XMLTV guide import from a file accessible to the NextPVR server or an allowlisted HTTPS URL.

### What's new

- Automatic XMLTV import from a server-accessible file or an allowlisted HTTPS URL.
- Daily scheduling with HH:mm time and IANA timezone.
- Refresh now button to trigger an import.
- Last attempt, last success, next run and import status indicators.
- Existing manual JSON and XMLTV imports remain available.
- XMLTV metadata and artwork are preserved.
- Independent settings for TVTV.ca, Gracenote and local sources.
- French and English interface, including localized file-size formatting.

### Security

- Access restricted to allowlisted local directories and HTTPS hosts.
- 2 MiB JSON and 64 MiB XMLTV size limits.
- No installation-specific personal configuration included.

### Validation

- Successful .NET 10 Release build.
- 99 .NET tests passed.
- 5 JavaScript tests passed.
- Automatic import verified at the scheduled time.
- French and English UI verified.
- Production environment was not modified during testing.
