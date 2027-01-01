# Artwork Portal 2.5.2 - Release Notes

## Fixes and improvements

- Improved Gracenote channel filtering based on configured selections.
- Added a 64-channel Gracenote catalog with natural numeric sorting.
- Improved manual channel selection and persistence.
- Preserved independent Gracenote and TVTV.ca settings.
- Strengthened XMLTV validation before guide publication.
- Improved Gracenote acquisition and processing.
- Localized empty-channel-selection errors in English and French.
- Updated module and installer versions to 2.5.2.

## Validation

- .NET 10 Release build successful.
- 87 automated tests passed.
- English and French validation messages verified in isolated Docker.
- Existing Gracenote selections preserved after rejected empty selections.

## Distribution

The release ZIP contains the .NET module and its documentation.
Gracenote scripts are distributed with the Docker image under
`/opt/gracenote/`.

Updating the DLL alone does not replace Gracenote scripts already
included in an existing Docker image.

## Precautions

- Back up configuration before upgrading.
- Preserve existing EPG guides and caches.
- Test the new image in an isolated environment.
- Do not replace production without validation.
- Local tests do not replace a complete live Gracenote acquisition.
