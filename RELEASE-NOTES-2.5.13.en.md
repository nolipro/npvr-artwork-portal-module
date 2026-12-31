# Artwork Portal 2.5.13

## Safe local EPG source removal

This release adds a safe way to remove a configured local
JSON/XML/XMLTV source without deleting physical files.

### New features

- Added **Remove source** in the Artwork Portal EPG interface.
- Added the same action to the embedded NextPVR EPG panel.
- Added bilingual confirmation dialogs.
- Added a protected API endpoint: `epg/local/remove`.
- Clears local import mode, location and automatic schedule.
- Preserves XMLTV files and existing channel associations.
- Keeps TVTV.ca and Gracenote settings independent.

### Security

- Requires authentication and CSRF validation.
- Respects read-only mode.
- Rejects removal during an active XMLTV import.
- Prevents stale configurations from restarting imports.
- Does not delete source files or generated XMLTV files.

### Validation

- Successful .NET 10 Release build.
- 102 automated .NET tests passed.
- JavaScript syntax validation passed.
- Local source removal and XMLTV preservation verified.
- Concurrent import protection verified.

### Compatibility

Existing TVTV.ca, Gracenote and local EPG settings remain
compatible. No automatic production deployment is performed.

No installation-specific personal configuration is included.
