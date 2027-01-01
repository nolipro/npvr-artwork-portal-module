using System.IO.Pipelines;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;

namespace NextPVR.ArtworkPortal;

/// <summary>
/// Adds Artwork Portal links and the optional palette theme to NextPVR's own web UI without
/// modifying any file on disk: an entry in the shared top navigation bar, an entry in the
/// Settings page's left sidebar, and a stylesheet link in every root HTML page. Responses for
/// those static assets are transformed in memory after NextPVR's authentication and static-file
/// middleware have handled them.
/// </summary>
public static class NextPvrUi
{
    private const string PageHeaderScriptTag = "<script src=\"components/page-header.js\"></script>";
    private const string HeaderAnchor = "<li id=\"nav-help\" class=\"nav-item\">";
    private const string HeaderMarker = "id=\"nav-artwork-portal\"";
    private const string SettingsMarker = "id=\"nav-artwork-portal-settings\"";
    private const string ThemeSettingsMarker = "id=\"nav-artwork-theme-settings\"";
    private const string ThemePanelMarker = "id=\"contentArtworkTheme\"";
    private const string ThemeScriptMarker = "id=\"nextpvr-settings-theme-script\"";
    private const string ContentAnchor = "<div id=\"content\">";
    private const string LogoutMarker = "id=\"logout\"";
    private const string SchedulesDirectMarker = "id=\"sdLogin\"";
    private const string SchedulesDirectSectionMarker = "id=\"nextpvr-sd-section\"";
    private const string EpgSectionMarker = "id=\"nextpvr-epg-section\"";
    private const string EpgStyleMarker = "id=\"nextpvr-epg-style\"";
    private const string EpgScriptMarker = "id=\"nextpvr-epg-script\"";
    private const string ThemeMarker = "id=\"nextpvr-theme\"";
    private const string PortalLink = "artwork-portal/index.html?v=" + PortalInfo.Version;
    private const string ThemeLink =
        "<link id=\"nextpvr-theme\" rel=\"stylesheet\" href=\"artwork-portal/theme-nextpvr.css?v=" +
        PortalInfo.Version + "\">";

    private static readonly string NavItem =
        "<li id=\"nav-artwork-portal\" class=\"nav-item\">" +
        $"<a class=\"nav-link\" href=\"{PortalLink}\">Artwork Portal</a></li>";

    private static readonly string SettingsItem =
        "<li>" +
        $"<a id=\"nav-artwork-portal-settings\" href=\"{PortalLink}\">" +
        "<i class=\"fa fa-image fa-fw sidebar-icon\"></i>" +
        "<span class=\"sidebar-label\">Artwork Portal</span></a></li>";

    private static string HtmlEscape(string value)
        => value.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&#39;", StringComparison.Ordinal);

    private static string BuildThemeSettingsItem(string lang)
    {
        var label = HtmlEscape(PortalI18n.Translate(lang, "theme.menuLabel"));
        var en = HtmlEscape(PortalI18n.Translate("en", "theme.menuLabel"));
        var fr = HtmlEscape(PortalI18n.Translate("fr", "theme.menuLabel"));
        return "<li>" +
            "<a id=\"nav-artwork-theme-settings\" href=\"#\">" +
            "<i class=\"fa fa-palette fa-fw sidebar-icon\"></i>" +
            $"<span class=\"sidebar-label\" data-ap-en=\"{en}\" data-ap-fr=\"{fr}\">{label}</span></a></li>";
    }

    private static readonly string[] EpgEmbedDictKeys =
    {
        "epg.enable", "epg.enableHint", "epg.sourceTvtv", "epg.sourceGracenote", "epg.sourceLocal",
        "epg.lineupEmpty", "epg.lineupChoose", "epg.lineupChooseHint", "epg.lineupHint",
        "epg.lineupLoading", "epg.lineupReady", "epg.lineupNone", "epg.lineupOffline",
        "epg.save", "epg.saveLocal", "epg.saveGracenote", "epg.saving", "epg.saved", "epg.savedAuto",
        "epg.refresh", "epg.refreshConfirm", "epg.refreshStarting", "epg.refreshStarted", "epg.refreshFailed",
        "epg.needPostal", "epg.needReception", "epg.needLineup", "epg.statusSource",
        "epg.statusLineup", "epg.statusZone", "epg.statusChannels", "epg.statusProgrammes",
        "epg.statusPeriod", "epg.statusUpdated", "epg.statusNever", "epg.statusSize",
        "epg.statusEmpty", "epg.statusReady", "epg.statusDownloading", "epg.statusDownloaded",
        "epg.importHint", "epg.gracenoteHint", "epg.file", "epg.gracenoteFile", "epg.chooseFile",
        "epg.noFile", "epg.import", "epg.gracenoteImport", "epg.importing", "epg.imported", "epg.importedFile",
        "epg.gracenoteImporting", "epg.gracenoteImported",
    "epg.localMode",
    "epg.localOff",
    "epg.localFile",
    "epg.localHttps",
    "epg.localLocation",
    "epg.localLocationPlaceholder",
    "epg.localStored",
    "epg.localNotStored",
    "epg.localAllowedHint",
    "epg.localTimeZone",
    "epg.localLastAttempt",
    "epg.localLastSuccess",
    "epg.localNextRun",
    "epg.localNoSchedule",
    "epg.localRunState",
    "epg.localRunning",
    "epg.localFailed",
    "epg.localIdle",
    "epg.localError",
    "epg.tooLarge", "epg.autoUpdateTitle",
        "epg.autoUpdateTime", "epg.autoUpdateHint", "epg.nextpvrSourceChecking",
        "epg.nextpvrSourcePresent", "epg.nextpvrSourceAdded", "epg.nextpvrSourceManual",
        "epg.antenna", "epg.cable", "epg.satellite", "unit.b", "unit.kb", "unit.mb", "unit.gb",
        "common.serverUnreachable", "epg.country", "epg.countryCanada", "epg.countryUsa",
        "epg.gracenotePostal", "epg.gracenoteUsername", "epg.gracenotePassword",
        "epg.gracenoteAccountHint", "epg.needGracenotePostal", "epg.needGracenoteCredentials",
        "epg.gracenoteDays", "epg.gracenoteDetailDays", "epg.oneDay", "epg.sevenDays",
        "epg.tenDays", "epg.fourteenDays", "epg.showSchedulesDirect",
        "epg.progressDownloaded", "epg.progressDuration", "epg.progressElapsed",
        "epg.statusDuration", "epg.statusDownloadTime", "epg.downloadedIn", "epg.durationValue", "epg.durationDays",
        "epg.channelMode", "epg.channelModeActive", "epg.channelModeAll", "epg.channelModeSelected",
        "epg.activeChannelsSelected", "epg.activeChannelsNoMatch", "epg.activeChannelsError",
        "epg.independentGuideHint", "epg.channelMappingHint", "epg.activeSources", "epg.active",
        "epg.inactive", "epg.autoMapping", "epg.autoMappingStatus", "epg.autoMappingUnavailable",
        "epg.loadChannels", "epg.selectAllChannels", "epg.clearChannels",
        "epg.hideUnselected", "epg.showUnselected", "epg.invalidLogo", "epg.channelFilter",
        "epg.channelFilterPlaceholder", "epg.channelSummary", "epg.includedChannels", "epg.includedAvailable", "epg.includedActive", "epg.includedUnknown", "epg.channelsRemoteOnly",
        "epg.channelsLoading", "epg.channelsLoaded", "epg.channelsEmpty", "epg.channelsNeedGuide",
        "epg.needSelectedChannels", "epg.sessionRequired", "epg.sessionSignIn"
    };

    private static string BuildEpgEmbed(string lang)
    {
        string T(string key) => HtmlEscape(PortalI18n.Translate(lang, key));
        string A(string key) =>
            $"data-ap-en=\"{HtmlEscape(PortalI18n.Translate("en", key))}\" data-ap-fr=\"{HtmlEscape(PortalI18n.Translate("fr", key))}\"";
        var bundle = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal)
        {
            ["fr"] = EpgEmbedDictKeys.ToDictionary(k => k, k => PortalI18n.Translate("fr", k), StringComparer.Ordinal),
            ["en"] = EpgEmbedDictKeys.ToDictionary(k => k, k => PortalI18n.Translate("en", k), StringComparer.Ordinal)
        };
        var json = JsonSerializer.Serialize(bundle, new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace("<", "\\u003c", StringComparison.Ordinal);

        return $$"""
<div class="container-fluid" id="nextpvr-epg-container">
<div id="nextpvr-epg-section" class="ap-epg-embed" data-ap-lang="{{HtmlEscape(lang)}}">
    <form id="apEpgForm" class="ap-epg-form" novalidate>
        <div class="ap-epg-grid">
            <div class="ap-epg-main">
                <div class="ap-epg-toprow">
                    <label class="ap-epg-check" for="apEpgEnabled">
                        <input type="checkbox" id="apEpgEnabled">
                        <span {{A("epg.enable")}}>{{T("epg.enable")}}</span>
                    </label>
                    <a id="nextpvr-epg-portal-button" class="btn btn-secondary btn-sm ap-epg-portal-btn" href="{{PortalLink}}&open=epg" target="_top">
                        <i class="fa fa-calendar-alt"></i> <span {{A("epg.open")}}>{{T("epg.open")}}</span>
                    </a>
                    <label class="ap-epg-check ap-epg-sd-toggle" for="apEpgShowSd">
                        <input type="checkbox" id="apEpgShowSd">
                        <span {{A("epg.showSchedulesDirect")}}>{{T("epg.showSchedulesDirect")}}</span>
                    </label>
                    <label class="ap-epg-source" for="apEpgSource">
                        <span {{A("epg.source")}}>{{T("epg.source")}}</span>
                        <select id="apEpgSource" class="form-control form-control-sm">
                            <option value="tvtv" {{A("epg.sourceTvtv")}}>{{T("epg.sourceTvtv")}}</option>
                            <option value="local" {{A("epg.sourceLocal")}}>{{T("epg.sourceLocal")}}</option>
                        </select>
                    </label>
                </div>
                <div id="apEpgTvtvFields" class="ap-epg-fields">
                    <label for="apEpgPostal" {{A("epg.postal")}}>{{T("epg.postal")}}</label>
                    <input id="apEpgPostal" type="text" class="form-control form-control-sm" maxlength="7" autocomplete="postal-code" placeholder="J0J 1R0" aria-required="true">
                    <label for="apEpgReception" {{A("epg.reception")}}>{{T("epg.reception")}}</label>
                    <select id="apEpgReception" class="form-control form-control-sm">
                        <option value="" {{A("epg.choose")}}>{{T("epg.choose")}}</option>
                        <option value="antenna" {{A("epg.antenna")}}>{{T("epg.antenna")}}</option>
                        <option value="cable" {{A("epg.cable")}}>{{T("epg.cable")}}</option>
                        <option value="satellite" {{A("epg.satellite")}}>{{T("epg.satellite")}}</option>
                        <option value="iptv">IPTV</option>
                    </select>
                    <label for="apEpgLineup" {{A("epg.lineup")}}>{{T("epg.lineup")}}</label>
                    <select id="apEpgLineup" class="form-control form-control-sm" disabled>
                        <option value="" {{A("epg.lineupEmpty")}}>{{T("epg.lineupEmpty")}}</option>
                    </select>
                    <p id="apEpgLineupHint" class="ap-epg-hint ap-epg-span" {{A("epg.lineupHint")}}>{{T("epg.lineupHint")}}</p>
                </div>
                <p id="apEpgTvtvHint" class="ap-epg-hint" {{A("epg.tvtvHint")}}>{{T("epg.tvtvHint")}}</p>
                <p id="apEpgNextpvrSource" class="ap-epg-hint" role="status" aria-live="polite" hidden></p>
                <div id="apEpgLocalPanel" class="ap-epg-local" hidden>
                    <p class="ap-epg-hint" {{A("epg.importHint")}}>{{T("epg.importHint")}}</p>
                    <div class="ap-epg-local-row">
                        <label for="apEpgFile" {{A("epg.file")}}>{{T("epg.file")}}</label>
                        <input id="apEpgFile" type="file" accept=".json,application/json" class="ap-epg-file-input" tabindex="-1" aria-hidden="true">
                        <label for="apEpgFile" id="apEpgFileButton" role="button" class="btn btn-secondary btn-sm ap-epg-file-button" tabindex="0" {{A("epg.chooseFile")}}>{{T("epg.chooseFile")}}</label>
                        <span id="apEpgFileName" class="ap-epg-file-name" aria-live="polite"></span>
                        <button type="button" id="apEpgImport" class="btn btn-secondary btn-sm" {{A("epg.import")}}>{{T("epg.import")}}</button>
                    </div>
                </div>
                <div id="apEpgLocalAutomatic" class="ap-epg-local" hidden>
<label for="apEpgLocalMode" {{A("epg.localMode")}}>{{T("epg.localMode")}}</label>
<select id="apEpgLocalMode" class="form-control form-control-sm">
<option value="" {{A("epg.localOff")}}>{{T("epg.localOff")}}</option>
<option value="file" {{A("epg.localFile")}}>{{T("epg.localFile")}}</option>
<option value="https" {{A("epg.localHttps")}}>{{T("epg.localHttps")}}</option>
</select>

<label for="apEpgLocalLocation" {{A("epg.localLocation")}}>{{T("epg.localLocation")}}</label>
<input id="apEpgLocalLocation"
       type="text"
       class="form-control form-control-sm"
       maxlength="2048"
       autocomplete="off"
       spellcheck="false">

<p id="apEpgLocalConfigured"
   class="ap-epg-hint"
   role="status"></p>

<p class="ap-epg-hint"
   {{A("epg.localAllowedHint")}}>{{T("epg.localAllowedHint")}}</p>
</div>

<div class="ap-epg-actions">
                    <button id="apEpgSave" type="submit" class="btn btn-primary btn-sm" {{A("epg.save")}}>{{T("epg.save")}}</button>
<button id="apEpgRemoveLocal" type="button" class="btn btn-secondary btn-sm" hidden disabled {{A("epg.removeLocal")}}>{{T("epg.removeLocal")}}</button>
<dialog id="apEpgRemoveLocalDialog" aria-labelledby="apEpgRemoveLocalTitle">
  <div class="ap-epg-confirm">
    <p id="apEpgRemoveLocalTitle" {{A("epg.removeLocalConfirm")}}>{{T("epg.removeLocalConfirm")}}</p>
    <div class="ap-epg-actions">
      <button id="apEpgRemoveLocalCancel" type="button" class="btn btn-secondary btn-sm" {{A("epg.removeLocalCancel")}}>{{T("epg.removeLocalCancel")}}</button>
      <button id="apEpgRemoveLocalConfirm" type="button" class="btn btn-primary btn-sm" {{A("epg.removeLocal")}}>{{T("epg.removeLocal")}}</button>
    </div>
  </div>
</dialog>

<button id="apEpgRefresh" type="button" class="btn btn-secondary btn-sm" hidden disabled {{A("epg.refresh")}}>{{T("epg.refresh")}}</button>
                    <a id="apEpgDownload" class="btn btn-secondary btn-sm" href="artwork-portal/api/epg/xmltv" download hidden {{A("epg.download")}}>{{T("epg.download")}}</a>
                </div>
                <p id="apEpgMessage" class="ap-epg-message" role="status" aria-live="polite"></p>
            </div>
            <div class="ap-epg-side">
                <div id="apEpgSchedule" class="ap-epg-schedule">
                    <div class="ap-epg-side-title" {{A("epg.autoUpdateTitle")}}>{{T("epg.autoUpdateTitle")}}</div>
                    <label class="ap-epg-time-row" for="apEpgAutoTime">
                        <span {{A("epg.autoUpdateTime")}}>{{T("epg.autoUpdateTime")}}</span>
                        <input id="apEpgAutoTime" type="time" class="form-control form-control-sm">
                    </label>
                    <label class="ap-epg-time-row" for="apEpgAutoZone">
<span {{A("epg.localTimeZone")}}>{{T("epg.localTimeZone")}}</span>
<input id="apEpgAutoZone"
       type="text"
       class="form-control form-control-sm"
       maxlength="64"
       placeholder="America/Toronto"
       autocomplete="off">
</label>
<p class="ap-epg-hint ap-epg-time-hint" {{A("epg.autoUpdateHint")}}>{{T("epg.autoUpdateHint")}}</p>
                </div>
                <section class="ap-epg-status-card" aria-labelledby="apEpgStatusTitle">
                    <h4 id="apEpgStatusTitle" {{A("epg.statusTitle")}}>{{T("epg.statusTitle")}}</h4>
                    <dl id="apEpgStatusList" class="ap-epg-status-list"></dl>
                    <div id="apEpgProgress" class="ap-epg-progress" hidden><div id="apEpgProgressBar" class="ap-epg-progress-bar"></div></div>
                    <p id="apEpgStatusMessage" class="ap-epg-hint" role="status" aria-live="polite"></p>
                </section>
            </div>
        </div>
    </form>
</div>
</div>
<script id="nextpvr-epg-i18n" type="application/json">{{json}}</script>
""";
    }

    /// <summary>
    /// Upgrades cached NextPVR pages from older portal versions: adds the Gracenote source,
    /// credentials and channel-selection markup next to the existing TVTV.ca controls.
    /// </summary>
    private static string EnsureEpgEmbedControls(string html, string lang)
    {
        string T(string key) => EpgText(lang, key);
        string A(string key) => EpgTextAttributes(key);

        if (!html.Contains("value=\"gracenote\"", StringComparison.Ordinal))
        {
            var sourceSelect = html.IndexOf("<select id=\"apEpgSource\"", StringComparison.Ordinal);
            var localOption = sourceSelect >= 0
                ? html.IndexOf("<option value=\"local\"", sourceSelect, StringComparison.Ordinal)
                : -1;
            if (localOption >= 0)
            {
                var option = $"<option value=\"gracenote\" {A("epg.sourceGracenote")}>{T("epg.sourceGracenote")}</option>\n                            ";
                html = html.Insert(localOption, option);
            }
        }
        if (!html.Contains("id=\"apEpgGracenoteFields\"", StringComparison.Ordinal))
        {
            var hint = html.IndexOf("<p id=\"apEpgTvtvHint\"", StringComparison.Ordinal);
            if (hint >= 0)
            {
                html = html.Insert(hint, BuildEpgGracenoteFields(lang) + BuildEpgChannelSelection(lang));
            }
        }
        else if (!html.Contains("id=\"apEpgGracenoteDetailDays\"", StringComparison.Ordinal))
        {
            var fieldsStart = html.IndexOf("<div id=\"apEpgGracenoteFields\"", StringComparison.Ordinal);
            var fieldsEnd = fieldsStart >= 0
                ? html.IndexOf("</div>", fieldsStart, StringComparison.Ordinal)
                : -1;
            if (fieldsEnd >= 0)
            {
                var blockEnd = fieldsEnd + "</div>".Length;
                if (blockEnd < html.Length && html[blockEnd] == '\n') blockEnd++;
                html = html.Remove(fieldsStart, blockEnd - fieldsStart)
                    .Insert(fieldsStart, BuildEpgGracenoteFields(lang));
            }
        }
        if (!html.Contains("id=\"apEpgHideUnselected\"", StringComparison.Ordinal))
        {
            var clearIdx = html.IndexOf("id=\"apEpgClearChannels\"", StringComparison.Ordinal);
            if (clearIdx >= 0)
            {
                var endTag = html.IndexOf("</button>", clearIdx, StringComparison.Ordinal);
                if (endTag >= 0)
                {
                    var insertAt = endTag + "</button>".Length;
                    var button = "\n        " +
                        $"<button id=\"apEpgHideUnselected\" type=\"button\" class=\"btn btn-secondary btn-sm\" aria-pressed=\"false\" {A("epg.hideUnselected")}>{T("epg.hideUnselected")}</button>";
                    html = html.Insert(insertAt, button);
                }
            }
        }
        if (!html.Contains("id=\"apEpgShowSd\"", StringComparison.Ordinal))
        {
            var portalButton = html.IndexOf("id=\"nextpvr-epg-portal-button\"", StringComparison.Ordinal);
            if (portalButton >= 0)
            {
                var tagEnd = html.IndexOf("</a>", portalButton, StringComparison.Ordinal);
                if (tagEnd >= 0)
                {
                    var insertAt = tagEnd + "</a>".Length;
                    var toggle = "\n                    <label class=\"ap-epg-check ap-epg-sd-toggle\" for=\"apEpgShowSd\">\n" +
                        "                        <input type=\"checkbox\" id=\"apEpgShowSd\">\n" +
                        $"                        <span {A("epg.showSchedulesDirect")}>{T("epg.showSchedulesDirect")}</span>\n" +
                        "                    </label>";
                    html = html.Insert(insertAt, toggle);
                }
            }
        }
        if (!html.Contains("class=\"ap-epg-enable-option\"", StringComparison.Ordinal))
        {
            const string enableStartTag = "<label class=\"ap-epg-check\" for=\"apEpgEnabled\">";
            var enableStart = html.IndexOf(enableStartTag, StringComparison.Ordinal);
            var enableEnd = enableStart >= 0
                ? html.IndexOf("</label>", enableStart, StringComparison.Ordinal)
                : -1;
            var actions = html.IndexOf("<div class=\"ap-epg-actions\">", StringComparison.Ordinal);
            if (enableStart >= 0 && enableEnd >= 0 && actions >= 0)
            {
                var enableControl = html.Substring(enableStart, enableEnd + "</label>".Length - enableStart);
                html = html.Remove(enableStart, enableControl.Length);
                actions = html.IndexOf("<div class=\"ap-epg-actions\">", StringComparison.Ordinal);
                var option = "<div class=\"ap-epg-enable-option\">\n" + enableControl + "\n" +
                    $"<p class=\"ap-epg-hint\" {A("epg.enableHint")}>{T("epg.enableHint")}</p>\n" +
                    "                </div>\n                ";
                html = html.Insert(actions, option);
            }
        }
        return html;
    }

    private static string ApplyEpgThemeClass(string html, bool originalTheme)
    {
        const string baseClass = "class=\"ap-epg-embed\"";
        const string originalClass = "class=\"ap-epg-embed ap-epg-original\"";
        if (originalTheme)
            return html.Contains(originalClass, StringComparison.Ordinal)
                ? html
                : html.Replace(baseClass, originalClass, StringComparison.Ordinal);
        return html.Contains(originalClass, StringComparison.Ordinal)
            ? html.Replace(originalClass, baseClass, StringComparison.Ordinal)
            : html;
    }

    private static string EnsureSchedulesDirectSection(string html)
    {
        if (html.Contains(SchedulesDirectSectionMarker, StringComparison.Ordinal))
            return html;
        var headingNeedle = ">Schedules Direct</h5>";
        var heading = html.IndexOf(headingNeedle, StringComparison.OrdinalIgnoreCase);
        if (heading < 0) return html;
        var headingStart = html.LastIndexOf("<h5", heading, StringComparison.OrdinalIgnoreCase);
        if (headingStart < 0) return html;
        var start = headingStart;
        var hr = html.LastIndexOf("<hr", headingStart, StringComparison.OrdinalIgnoreCase);
        if (hr >= 0) start = hr;
        var form = html.IndexOf("<form", headingStart, StringComparison.OrdinalIgnoreCase);
        if (form < 0) return html;
        var formEnd = html.IndexOf("</form>", form, StringComparison.OrdinalIgnoreCase);
        if (formEnd < 0) return html;
        var end = formEnd + "</form>".Length;
        var before = html[..start];
        var content = html[start..end];
        var after = html[end..];
        return before +
            "<div id=\"nextpvr-sd-section\" class=\"nextpvr-sd-section\">\n" +
            content +
            "\n</div>" +
            after;
    }

    private static string BuildEpgGracenoteFields(string lang)
    {
        string T(string key) => EpgText(lang, key);
        string A(string key) => EpgTextAttributes(key);
        return "<div id=\"apEpgGracenoteFields\" class=\"ap-epg-fields\" hidden>\n" +
            $" <label for=\"apEpgGracenoteDays\" {A("epg.gracenoteDays")}>{T("epg.gracenoteDays")}</label>\n" +
            " <select id=\"apEpgGracenoteDays\" class=\"form-control form-control-sm\">\n" +
            $" <option value=\"7\" {A("epg.sevenDays")}>{T("epg.sevenDays")}</option>\n" +
            $" <option value=\"10\" {A("epg.tenDays")}>{T("epg.tenDays")}</option>\n" +
            $" <option value=\"14\" {A("epg.fourteenDays")}>{T("epg.fourteenDays")}</option>\n" +
            " </select>\n" +
            $" <label for=\"apEpgGracenoteDetailDays\" {A("epg.gracenoteDetailDays")}>{T("epg.gracenoteDetailDays")}</label>\n" +
            " <select id=\"apEpgGracenoteDetailDays\" class=\"form-control form-control-sm\">\n" +
            $" <option value=\"1\" {A("epg.oneDay")}>{T("epg.oneDay")}</option>\n" +
            $" <option value=\"7\" {A("epg.sevenDays")}>{T("epg.sevenDays")}</option>\n" +
            $" <option value=\"14\" {A("epg.fourteenDays")}>{T("epg.fourteenDays")}</option>\n" +
            " </select>\n" +
            $"    <label for=\"apEpgGracenoteCountry\" {A("epg.country")}>{T("epg.country")}</label>\n" +
            "    <select id=\"apEpgGracenoteCountry\" class=\"form-control form-control-sm\">\n" +
            $"        <option value=\"CA\" {A("epg.countryCanada")}>{T("epg.countryCanada")}</option>\n" +
            $"        <option value=\"US\" {A("epg.countryUsa")}>{T("epg.countryUsa")}</option>\n" +
            "    </select>\n" +
            $"    <label for=\"apEpgGracenotePostal\" {A("epg.gracenotePostal")}>{T("epg.gracenotePostal")}</label>\n" +
            "    <input id=\"apEpgGracenotePostal\" type=\"text\" class=\"form-control form-control-sm\" maxlength=\"10\" autocomplete=\"postal-code\">\n" +
            $"    <label for=\"apEpgGracenoteUsername\" {A("epg.gracenoteUsername")}>{T("epg.gracenoteUsername")}</label>\n" +
            "    <input id=\"apEpgGracenoteUsername\" type=\"text\" class=\"form-control form-control-sm\" maxlength=\"320\" autocomplete=\"username\">\n" +
            $"    <label for=\"apEpgGracenotePassword\" {A("epg.gracenotePassword")}>{T("epg.gracenotePassword")}</label>\n" +
            "    <input id=\"apEpgGracenotePassword\" type=\"password\" class=\"form-control form-control-sm\" maxlength=\"1024\" autocomplete=\"new-password\">\n" +
            $"    <p class=\"ap-epg-hint ap-epg-span\" {A("epg.gracenoteAccountHint")}>{T("epg.gracenoteAccountHint")}</p>\n" +
            "</div>\n";
    }

    private static string BuildEpgChannelSelection(string lang)
    {
        string T(string key) => EpgText(lang, key);
        string A(string key) => EpgTextAttributes(key);
        return $"<p id=\"apEpgIndependentGuideHint\" class=\"ap-epg-hint ap-epg-span\" {A("epg.independentGuideHint")}>{T("epg.independentGuideHint")}</p>\n" +
            $"<p id=\"apEpgChannelMappingHint\" class=\"ap-epg-hint ap-epg-span\" {A("epg.channelMappingHint")}>{T("epg.channelMappingHint")}</p>\n" +
            "<div id=\"apEpgChannelSelection\" class=\"ap-epg-fields\" hidden>\n" +
            $"    <span id=\"apEpgChannelModeLabel\" class=\"ap-epg-field-label\" {A("epg.channelMode")}>{T("epg.channelMode")}</span>\n" +
            "    <div class=\"ap-epg-channel-mode\">\n" +
            $"        <label><input id=\"apEpgChannelModeActive\" name=\"apEpgChannelMode\" type=\"radio\" value=\"active\"> <span {A("epg.channelModeActive")}>{T("epg.channelModeActive")}</span></label>\n" +
            $"        <label><input id=\"apEpgChannelModeAll\" name=\"apEpgChannelMode\" type=\"radio\" value=\"all\" checked> <span {A("epg.channelModeAll")}>{T("epg.channelModeAll")}</span></label>\n" +
            $"        <label><input id=\"apEpgChannelModeSelected\" name=\"apEpgChannelMode\" type=\"radio\" value=\"selected\"> <span {A("epg.channelModeSelected")}>{T("epg.channelModeSelected")}</span></label>\n" +
            "    </div>\n" +
            "    <div class=\"ap-epg-channel-tools ap-epg-span\">\n" +
            $"        <button id=\"apEpgLoadChannels\" type=\"button\" class=\"btn btn-secondary btn-sm\" {A("epg.loadChannels")}>{T("epg.loadChannels")}</button>\n" +
            $"        <button id=\"apEpgSelectAllChannels\" type=\"button\" class=\"btn btn-secondary btn-sm\" {A("epg.selectAllChannels")}>{T("epg.selectAllChannels")}</button>\n" +
            $"        <button id=\"apEpgClearChannels\" type=\"button\" class=\"btn btn-secondary btn-sm\" {A("epg.clearChannels")}>{T("epg.clearChannels")}</button>\n" +
            $"        <button id=\"apEpgHideUnselected\" type=\"button\" class=\"btn btn-secondary btn-sm\" aria-pressed=\"false\" {A("epg.hideUnselected")}>{T("epg.hideUnselected")}</button>\n" +
            "    </div>\n" +
            "    <p id=\"apEpgChannelMessage\" class=\"ap-epg-hint ap-epg-span\" role=\"status\" aria-live=\"polite\"></p>\n" +
            "    <div class=\"ap-epg-channel-filter ap-epg-span\">\n" +
            $"        <label for=\"apEpgChannelFilter\" {A("epg.channelFilter")}>{T("epg.channelFilter")}</label>\n" +
            $"        <input id=\"apEpgChannelFilter\" type=\"search\" class=\"form-control form-control-sm\" autocomplete=\"off\" placeholder=\"{T("epg.channelFilterPlaceholder")}\" {EpgPlaceholderAttributes("epg.channelFilterPlaceholder")}>\n" +
            "        <span id=\"apEpgChannelSummary\" class=\"ap-epg-channel-summary\" role=\"status\" aria-live=\"polite\"></span>\n" +
            "    </div>\n" +
            "    <div id=\"apEpgChannelList\" class=\"ap-epg-channel-list ap-epg-span\" role=\"group\" aria-labelledby=\"apEpgChannelModeLabel\"></div>\n" +
            "</div>\n";
    }

    private static string EpgPlaceholderAttributes(string key) =>
        $"data-ap-en-placeholder=\"{HtmlEscape(PortalI18n.Translate("en", key))}\" " +
        $"data-ap-fr-placeholder=\"{HtmlEscape(PortalI18n.Translate("fr", key))}\"";

    private static string EpgTextAttributes(string key) =>
        $"data-ap-en=\"{HtmlEscape(PortalI18n.Translate("en", key))}\" " +
        $"data-ap-fr=\"{HtmlEscape(PortalI18n.Translate("fr", key))}\"";

    private static string EpgText(string lang, string key) => HtmlEscape(PortalI18n.Translate(lang, key));

    private static string BuildThemePanel(string chosen, bool envForced, string lang)
    {
        string T(string key) => HtmlEscape(PortalI18n.Translate(lang, key));
        // Both languages are embedded so the client script can follow NextPVR's own UI language
        // (localStorage.preferredLanguage), which is chosen in the browser and unknown server-side.
        string A(string key) =>
            $"data-ap-en=\"{HtmlEscape(PortalI18n.Translate("en", key))}\" data-ap-fr=\"{HtmlEscape(PortalI18n.Translate("fr", key))}\"";
        var artworkActive = chosen == PortalTheme.Artwork;
        var disabled = envForced ? " disabled" : "";
        var forcedNotice = envForced
            ? $"    <p class=\"text-warning mt-3 mb-0\" {A("theme.envForced")}>{T("theme.envForced")}</p>\n"
            : "";
        return $$"""
<div id="contentArtworkTheme" class="content" style="display: none" data-ap-theme="{{chosen}}" data-ap-env-forced="{{(envForced ? "true" : "false")}}" data-ap-error="{{T("theme.saveError")}}" data-ap-error-en="{{HtmlEscape(PortalI18n.Translate("en", "theme.saveError"))}}" data-ap-error-fr="{{HtmlEscape(PortalI18n.Translate("fr", "theme.saveError"))}}">
    <h5 {{A("theme.heading")}}>{{T("theme.heading")}}</h5>
    <p class="text-secondary" {{A("theme.description")}}>{{T("theme.description")}}</p>
    <div style="display: flex; flex-wrap: wrap; gap: 12px;">
        <button type="button" class="btn {{(artworkActive ? "btn-primary" : "btn-secondary")}}" data-ap-theme-choice="artwork" aria-pressed="{{(artworkActive ? "true" : "false")}}" style="white-space: normal; text-align: left; max-width: 320px;"{{disabled}}>
            <i class="fa fa-palette fa-fw"></i> <strong {{A("theme.artworkTitle")}}>{{T("theme.artworkTitle")}}</strong><br>
            <small {{A("theme.artworkDesc")}}>{{T("theme.artworkDesc")}}</small>
        </button>
        <button type="button" class="btn {{(!artworkActive ? "btn-primary" : "btn-secondary")}}" data-ap-theme-choice="original" aria-pressed="{{(!artworkActive ? "true" : "false")}}" style="white-space: normal; text-align: left; max-width: 320px;"{{disabled}}>
            <i class="fa fa-undo fa-fw"></i> <strong {{A("theme.originalTitle")}}>{{T("theme.originalTitle")}}</strong><br>
            <small {{A("theme.originalDesc")}}>{{T("theme.originalDesc")}}</small>
        </button>
    </div>
{{forcedNotice}}    <p id="apThemeMessage" class="mt-2 mb-0" role="status"></p>
</div>
""";
    }

    private const string ThemeSettingsScript = """
<script id="nextpvr-settings-theme-script">
(function () {
    var ACTIVE = "btn-primary";
    var IDLE = "btn-secondary";
    function panel() { return document.getElementById("contentArtworkTheme"); }
    // NextPVR keeps its UI language in localStorage.preferredLanguage: missing or "Default"
    // means the original English menus. The Theme entry follows that: English menus -> English,
    // any other menu language -> French, as requested.
    function uiLang() {
        try {
            var preferred = window.localStorage ? window.localStorage.getItem("preferredLanguage") : null;
            if (preferred == null) return "en";
            preferred = String(preferred).replace(/^\s+|\s+$/g, "").toLowerCase();
            return (preferred === "" || preferred === "default" || preferred === "english") ? "en" : "fr";
        } catch (e) {
            return null;
        }
    }
    function applyLanguage() {
        var lang = uiLang();
        if (!lang) return null;
        var nodes = document.querySelectorAll("[data-ap-en][data-ap-fr]");
        for (var i = 0; i < nodes.length; i++) {
            var value = nodes[i].getAttribute("data-ap-" + lang);
            if (value != null) nodes[i].textContent = value;
        }
        var p = panel();
        if (p) {
            p.setAttribute("lang", lang);
            var err = p.getAttribute("data-ap-error-" + lang);
            if (err != null) p.setAttribute("data-ap-error", err);
        }
        return lang;
    }
    function applyActive(theme) {
        var p = panel();
        if (!p) return;
        p.setAttribute("data-ap-theme", theme);
        var buttons = p.querySelectorAll("[data-ap-theme-choice]");
        for (var i = 0; i < buttons.length; i++) {
            var b = buttons[i];
            var active = b.getAttribute("data-ap-theme-choice") === theme;
            b.classList.toggle(ACTIVE, active);
            b.classList.toggle(IDLE, !active);
            b.setAttribute("aria-pressed", active ? "true" : "false");
        }
    }
    function showPanel() {
        if (typeof window.settingsTabs !== "undefined") {
            window.settingsTabs.theme = { content: "#contentArtworkTheme" };
        }
        if (typeof window.selectSettingsTab === "function") {
            window.selectSettingsTab("theme");
            return;
        }
        var contents = document.querySelectorAll("#content > .content");
        for (var i = 0; i < contents.length; i++) contents[i].style.display = "none";
        var p = panel();
        if (p) p.style.display = "block";
    }
    function saveTheme(theme) {
        var p = panel();
        if (!p || p.getAttribute("data-ap-env-forced") === "true") return;
        var msg = document.getElementById("apThemeMessage");
        if (msg) { msg.textContent = ""; msg.className = "mt-2 mb-0"; }
        var previous = p.getAttribute("data-ap-theme") || "artwork";
        applyActive(theme);
        fetch("artwork-portal/api/theme", {
            method: "POST",
            credentials: "same-origin",
            headers: { "Content-Type": "application/json", "X-Portal-Action": "1" },
            body: JSON.stringify({ theme: theme })
        }).then(function (response) {
            if (!response.ok) throw new Error("HTTP " + response.status);
            return response.json();
        }).then(function () {
            window.location.reload();
        }).catch(function () {
            applyActive(previous);
            if (msg) {
                msg.className = "mt-2 mb-0 text-danger";
                msg.textContent = p.getAttribute("data-ap-error") || "Error";
            }
        });
    }
    function init() {
        if (typeof window.settingsTabs !== "undefined") {
            window.settingsTabs.theme = { content: "#contentArtworkTheme" };
        }
        var p = panel();
        if (p) applyActive(p.getAttribute("data-ap-theme") || "artwork");
        applyLanguage();
        if (window.__apThemeSettingsWired) return;
        window.__apThemeSettingsWired = true;
        if (typeof window.showTab === "function" && !window.showTab.__apThemeWrapped) {
            var originalShowTab = window.showTab;
            var wrappedShowTab = function (tabName) {
                if (tabName !== "#contentArtworkTheme") {
                    var existing = panel();
                    if (existing) existing.style.display = "none";
                }
                return originalShowTab(tabName);
            };
            wrappedShowTab.__apThemeWrapped = true;
            window.showTab = wrappedShowTab;
        }
        // Delegated on document so the handlers survive NextPVR's Vue mount replacing #app.
        document.addEventListener("click", function (e) {
            var target = e.target;
            if (!target || !target.closest) return;
            var item = target.closest("#nav-artwork-theme-settings");
            if (item) {
                e.preventDefault();
                showPanel();
                return;
            }
            var choice = target.closest("#contentArtworkTheme [data-ap-theme-choice]");
            if (choice) {
                e.preventDefault();
                saveTheme(choice.getAttribute("data-ap-theme-choice"));
            }
        });
    }
    if (typeof window.settingsTabs !== "undefined") {
        window.settingsTabs.theme = { content: "#contentArtworkTheme" };
    }
    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
    window.addEventListener("load", function () {
        if (typeof window.settingsTabs !== "undefined") {
            window.settingsTabs.theme = { content: "#contentArtworkTheme" };
        }
        var p = panel();
        if (p) applyActive(p.getAttribute("data-ap-theme") || "artwork");
        // Re-apply after NextPVR's translatePage() has run on load.
        applyLanguage();
    });
})();
</script>
""";

    private enum Target
    {
        None,
        Html,
        PageHeaderJs,
    }

    public static IApplicationBuilder UseNextPvrUiIntegration(this IApplicationBuilder app, bool? themeEnabled = null)
    {
        return app.Use(async (ctx, next) =>
        {
            var target = ResolveTarget(ctx.Request);
            if (target == Target.None)
            {
                await next().ConfigureAwait(false);
                return;
            }

            // Theme injection follows the runtime state: NPVR_THEME can force the original theme,
            // otherwise the choice saved from the Settings page applies (Artwork by default).
            // Tests may pass an explicit override, and a missing runtime falls back to enabled.
            var runtime = ctx.RequestServices?.GetService<PortalRuntime>();
            var injectTheme = themeEnabled ?? runtime?.IsThemeEnabled ?? true;
            var themeChoice = runtime?.ThemePreference.Current ?? PortalTheme.Artwork;
            var themeEnvForced = runtime?.ThemeEnvForced ?? false;
            var lang = PortalI18n.ResolveRequest(ctx);

            // Ask NextPVR for the current, uncompressed representation of these files so
            // runtime injection is not bypassed by response compression or conditional caching.
            var requestHeaders = ctx.Request.Headers;
            requestHeaders.Remove("Accept-Encoding");
            requestHeaders.Remove("If-None-Match");
            requestHeaders.Remove("If-Modified-Since");
            requestHeaders.Remove("If-Range");
            requestHeaders.Remove("Range");

            var originalFeature = ctx.Features.Get<IHttpResponseBodyFeature>();
            if (originalFeature == null)
            {
                await next().ConfigureAwait(false);
                return;
            }

            using var buffer = new MemoryStream();
            ctx.Features.Set<IHttpResponseBodyFeature>(new BufferingBodyFeature(originalFeature, buffer));
            try
            {
                await next().ConfigureAwait(false);
            }
            finally
            {
                ctx.Features.Set(originalFeature);
            }

            var captured = buffer.ToArray();
            var output = captured;
            var contentType = ctx.Response.ContentType ?? "";
            var contentEncoding = ctx.Response.Headers.ContentEncoding.ToString();
            if (ctx.Response.StatusCode == StatusCodes.Status200OK
                && string.IsNullOrEmpty(contentEncoding)
                && MatchesContentType(target, contentType))
            {
                var transformed = target == Target.Html
                    ? TransformHtml(
                        captured,
                        injectTheme,
                        themeChoice,
                        themeEnvForced,
                        lang,
                        injectGuideBadges: ctx.Request.Path.Value?.Equals(
                            "/guide.html",
                            StringComparison.OrdinalIgnoreCase) == true)
                    : TransformPageHeader(captured);
                if (!transformed.AsSpan().SequenceEqual(captured))
                {
                    output = transformed;
                    ctx.Response.ContentLength = output.Length;
                    ctx.Response.Headers.ContentLength = output.Length;
                    ApplyNoCacheHeaders(ctx.Response);
                }
            }

            if (output.Length > 0)
            {
                try
                {
                    await originalFeature.Stream.WriteAsync(output, ctx.RequestAborted).ConfigureAwait(false);
                    await originalFeature.Stream.FlushAsync(ctx.RequestAborted).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
                {
                    // client went away
                }
                catch (IOException)
                {
                    ctx.Abort();
                }
            }
        });
    }

    internal static byte[] TransformHtml(
        byte[] body,
        bool themeEnabled = true,
        string? themeChoice = null,
        bool themeEnvForced = false,
        string? lang = null,
        bool injectGuideBadges = false)
    {
        var text = Encoding.UTF8.GetString(body);
        var updated = text;
        var changed = false;
        var chosenTheme = PortalTheme.Normalize(themeChoice) ?? PortalTheme.Artwork;
        var originalTheme = !themeEnabled || chosenTheme == PortalTheme.Original;
        var language = string.IsNullOrEmpty(lang) ? PortalI18n.DefaultLang : lang;

        if (themeEnabled && !updated.Contains(ThemeMarker, StringComparison.Ordinal))
        {
            var headIdx = updated.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (headIdx >= 0)
            {
                updated = updated.Insert(headIdx, "    " + ThemeLink + "\n");
                changed = true;
            }
        }

        var logoutIdx = updated.IndexOf(LogoutMarker, StringComparison.Ordinal);
        if (logoutIdx >= 0)
        {
            var liIdx = updated.LastIndexOf("<li>", logoutIdx, StringComparison.Ordinal);
            if (liIdx >= 0)
            {
                var hasThemeItem = updated.Contains(ThemeSettingsMarker, StringComparison.Ordinal);
                var hasPortalItem = updated.Contains(SettingsMarker, StringComparison.Ordinal);
                if (!hasThemeItem || !hasPortalItem)
                {
                    var insertion = new StringBuilder();
                    if (!hasThemeItem)
                    {
                        insertion.Append(BuildThemeSettingsItem(language));
                        insertion.Append("\n                        ");
                    }
                    if (!hasPortalItem)
                    {
                        insertion.Append(SettingsItem);
                        insertion.Append("\n                        ");
                    }
                    updated = updated.Insert(liIdx, insertion.ToString());
                    changed = true;
                }
            }

            // Settings theme panel: sits inside #content next to NextPVR's own tab panels.
            if (!updated.Contains(ThemePanelMarker, StringComparison.Ordinal))
            {
                var contentIdx = updated.IndexOf(ContentAnchor, StringComparison.Ordinal);
                if (contentIdx >= 0)
                {
                    var insertAt = contentIdx + ContentAnchor.Length;
                    updated = updated.Insert(insertAt,
                        "\n" + BuildThemePanel(chosenTheme, themeEnvForced, language) + "\n");
                    changed = true;
                }
            }

            // Small script wiring the sidebar entry into NextPVR's tab switcher and saving the choice.
            if (!updated.Contains(ThemeScriptMarker, StringComparison.Ordinal))
            {
                var bodyIdx = updated.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                if (bodyIdx >= 0)
                {
                    updated = updated.Insert(bodyIdx, ThemeSettingsScript + "\n");
                    changed = true;
                }
            }
        }

        // EPG configuration panel on NextPVR's Guide setup page (/epg.html), under Schedules
        // Direct. It is placed after the Vue mount (<div id="app">...</div>) so NextPVR's Vue
        // template compilation cannot strip the stylesheet link or re-render our listeners away.
        if (!updated.Contains(EpgSectionMarker, StringComparison.Ordinal))
        {
            var sdIdx = updated.IndexOf(SchedulesDirectMarker, StringComparison.Ordinal);
            if (sdIdx >= 0)
            {
                var formEnd = updated.IndexOf("</form>", sdIdx, StringComparison.OrdinalIgnoreCase);
                if (formEnd > 0)
                {
                    var insertAt = -1;
                    var scriptIdx = updated.IndexOf("<script", formEnd, StringComparison.OrdinalIgnoreCase);
                    if (scriptIdx > formEnd)
                    {
                        var appClose = updated.LastIndexOf("</div>", scriptIdx, StringComparison.OrdinalIgnoreCase);
                        if (appClose >= formEnd) insertAt = appClose + "</div>".Length;
                    }
                    if (insertAt < 0)
                    {
                        var bodyEnd = updated.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                        var appClose = bodyEnd > formEnd
                            ? updated.LastIndexOf("</div>", bodyEnd, StringComparison.OrdinalIgnoreCase)
                            : -1;
                        if (appClose >= formEnd) insertAt = appClose + "</div>".Length;
                    }
                    if (insertAt >= 0)
                    {
                        updated = updated.Insert(insertAt, "\n" + BuildEpgEmbed(language) + "\n");
                        changed = true;
                    }
                }
            }
        }
        if (updated.Contains(EpgSectionMarker, StringComparison.Ordinal))
        {
            var upgraded = EnsureEpgEmbedControls(updated, language);
            if (!string.Equals(updated, upgraded, StringComparison.Ordinal))
            {
                updated = upgraded;
                changed = true;
            }
            var wrapped = EnsureSchedulesDirectSection(updated);
            if (!string.Equals(updated, wrapped, StringComparison.Ordinal))
            {
                updated = wrapped;
                changed = true;
            }
            var themed = ApplyEpgThemeClass(updated, originalTheme);
            if (!string.Equals(updated, themed, StringComparison.Ordinal))
            {
                updated = themed;
                changed = true;
            }
        }
        if (updated.Contains(EpgSectionMarker, StringComparison.Ordinal) &&
            !updated.Contains(EpgStyleMarker, StringComparison.Ordinal))
        {
            var headEnd = updated.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
            if (headEnd >= 0)
            {
                updated = updated.Insert(headEnd,
                    $"<link id=\"nextpvr-epg-style\" rel=\"stylesheet\" href=\"artwork-portal/epg-nextpvr.css?v={PortalInfo.Version}\">\n");
                changed = true;
            }
        }
        if (updated.Contains(EpgSectionMarker, StringComparison.Ordinal) &&
            !updated.Contains(EpgScriptMarker, StringComparison.Ordinal))
        {
            var bodyIdx = updated.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
            if (bodyIdx >= 0)
            {
                updated = updated.Insert(bodyIdx,
                    $"<script id=\"nextpvr-epg-script\" src=\"artwork-portal/epg-nextpvr.js?v={PortalInfo.Version}\"></script>\n");
                changed = true;
            }
        }


        // Complementary badges for the native NextPVR TV guide only.
        if (injectGuideBadges)
        {
            if (!updated.Contains("id=\"ap-guide-badges-style\"", StringComparison.Ordinal))
            {
                var headEnd = updated.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
                if (headEnd >= 0)
                {
                    updated = updated.Insert(headEnd,
                        $"<link id=\"ap-guide-badges-style\" rel=\"stylesheet\" href=\"artwork-portal/guide-badges.css?v={PortalInfo.Version}\">\n");
                    changed = true;
                }
            }

            if (!updated.Contains("id=\"ap-guide-badges-script\"", StringComparison.Ordinal))
            {
                var bodyEnd = updated.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
                if (bodyEnd >= 0)
                {
                    updated = updated.Insert(bodyEnd,
                        $"<script id=\"ap-guide-badges-script\" src=\"artwork-portal/guide-badges.js?v={PortalInfo.Version}\"></script>\n");
                    changed = true;
                }
            }
        }

        var versionedScript = $"<script src=\"components/page-header.js?v={PortalInfo.Version}\"></script>";
        if (updated.Contains(PageHeaderScriptTag, StringComparison.Ordinal))
        {
            updated = updated.Replace(PageHeaderScriptTag, versionedScript, StringComparison.Ordinal);
            changed = true;
        }

        return changed ? Encoding.UTF8.GetBytes(updated) : body;
    }

    internal static byte[] TransformPageHeader(byte[] body)
    {
        var text = Encoding.UTF8.GetString(body);
        if (text.Contains(HeaderMarker, StringComparison.Ordinal)) return body;
        var idx = text.IndexOf(HeaderAnchor, StringComparison.Ordinal);
        if (idx < 0) return body;
        var updated = text[..idx] + NavItem + text[idx..];
        return Encoding.UTF8.GetBytes(updated);
    }

    private static Target ResolveTarget(HttpRequest request)
    {
        if (!HttpMethods.IsGet(request.Method)) return Target.None;
        var path = request.Path.Value ?? "";
        // Root-level NextPVR pages only: /artwork-portal/* and asset subfolders are excluded.
        if (path == "/")
            return Target.Html;
        if (path.StartsWith('/')
            && path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
            && path.IndexOf('/', 1) < 0)
            return Target.Html;
        if (path.Equals("/components/page-header.js", StringComparison.OrdinalIgnoreCase))
            return Target.PageHeaderJs;
        return Target.None;
    }

    private static void ApplyNoCacheHeaders(HttpResponse response)
    {
        response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        response.Headers.Pragma = "no-cache";
        response.Headers.Expires = "0";
        response.Headers["CDN-Cache-Control"] = "no-store";
        response.Headers["Cloudflare-CDN-Cache-Control"] = "no-store";
        response.Headers.Remove("ETag");
        response.Headers.Remove("Last-Modified");
        response.Headers.Remove("Content-Encoding");
    }

    private static bool MatchesContentType(Target target, string contentType)
    {
        if (target == Target.Html)
            return contentType.Contains("text/html", StringComparison.OrdinalIgnoreCase);
        return contentType.Contains("javascript", StringComparison.OrdinalIgnoreCase)
            || contentType.Contains("ecmascript", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Captures static-file writes (including SendFileAsync) in memory so the response can be
    /// transformed before it is sent. Headers are left untouched until the wrapper is removed.
    /// </summary>
    private sealed class BufferingBodyFeature : IHttpResponseBodyFeature
    {
        private readonly IHttpResponseBodyFeature _inner;
        private readonly MemoryStream _buffer;
        private readonly PipeWriter _writer;

        public BufferingBodyFeature(IHttpResponseBodyFeature inner, MemoryStream buffer)
        {
            _inner = inner;
            _buffer = buffer;
            _writer = PipeWriter.Create(buffer, new StreamPipeWriterOptions(leaveOpen: true));
        }

        public Stream Stream => _buffer;
        public PipeWriter Writer => _writer;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CompleteAsync() => Task.CompletedTask;
        public void DisableBuffering() { }

        public async Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken = default)
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (offset > 0) fs.Seek(offset, SeekOrigin.Begin);
            var remaining = count ?? Math.Max(0, fs.Length - offset);
            var chunk = new byte[64 * 1024];
            while (remaining > 0)
            {
                var read = await fs.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, remaining)),
                    cancellationToken).ConfigureAwait(false);
                if (read <= 0) break;
                await _buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                remaining -= read;
            }
        }
    }
}
