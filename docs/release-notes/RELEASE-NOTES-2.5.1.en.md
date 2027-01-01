# Artwork Portal 2.5.1 - Release Notes

## Fixes and improvements

- Improved Gracenote runtime paths.
- Configurable delay between Gracenote requests.
- HTTP 429 and Retry-After handling.
- Improved EPG acquisition progress reporting.
- GZIP integrity validation using CRC32 and ISIZE.
- Series cache reconstruction using seriesId and deterministic selection.
- Preservation of invalid files during non-destructive index reconstruction.
- Stronger XMLTV validation before publication.
- Updated module and installer versions.

## Validation

- .NET 10 build successful.
- 84 automated tests passed.
- 7 Retry-After tests passed.
- XMLTV acceptance and rejection scenarios passed.
- 5 GZIP integrity tests passed.
- Series cache reconstruction and deterministic selection validated.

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
- Do not replace a production installation without validation.
- Local tests do not replace a complete live Gracenote acquisition.
