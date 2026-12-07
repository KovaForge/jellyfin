using System;
using Jellyfin.Api.Models;

namespace Jellyfin.Api.Helpers;

/// <summary>
/// Built-in Dashboard Settings page for Host Blending (Symbiote Adaptation).
/// </summary>
public static class HostBlendingPage
{
    /// <summary>
    /// Route name used by Jellyfin Web configuration page navigation.
    /// </summary>
    public const string PageName = "HostBlending";

    /// <summary>
    /// Stable synthetic plugin ID for menu registration.
    /// </summary>
    public static readonly Guid BuiltInPageId = new("8d5c9a42-7f1e-4b3a-9c6e-2f10a4d8e901");

    /// <summary>
    /// Gets the sidebar menu metadata for Host Blending.
    /// </summary>
    /// <returns>The <see cref="ConfigurationPageInfo"/>.</returns>
    public static ConfigurationPageInfo GetPageInfo()
    {
        return new ConfigurationPageInfo
        {
            Name = PageName,
            DisplayName = "Host Blending",
            EnableInMainMenu = true,
            MenuSection = "server",
            MenuIcon = "memory",
            PluginId = BuiltInPageId
        };
    }

    /// <summary>
    /// Gets the HTML fragment rendered inside Jellyfin's Dashboard configuration container.
    /// </summary>
    /// <returns>The HTML string.</returns>
    public static string GetHtml()
    {
        return """
<div id="HostBlendingPage" data-role="page" class="page type-interior pluginConfigurationPage">
  <style>
    .hb-wrap { max-width: 980px; margin: 0 auto; display: flex; flex-direction: column; gap: 18px; }
    .hb-header { display: flex; align-items: flex-start; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
    .hb-title { margin: 0; font-size: 1.7em; font-weight: 600; }
    .hb-sub { margin: 4px 0 0; opacity: 0.78; font-size: 0.96em; }
    .hb-actions { display: flex; gap: 10px; align-items: center; flex-wrap: wrap; }
    .hb-pill { display: inline-flex; align-items: center; gap: 6px; padding: 5px 12px; border-radius: 999px; font-size: 0.85em; font-weight: 600; border: 1px solid rgba(255,255,255,0.2); }
    .hb-pill.blended { background: rgba(34, 197, 94, 0.16); color: #86efac; border-color: rgba(34, 197, 94, 0.45); }
    .hb-pill.needs { background: rgba(245, 158, 11, 0.16); color: #fde68a; border-color: rgba(245, 158, 11, 0.45); }
    .hb-banner { padding: 12px 16px; border-radius: 8px; display: none; font-size: 0.95em; }
    .hb-banner.show { display: block; }
    .hb-banner.ok { background: rgba(34, 197, 94, 0.15); border: 1px solid rgba(34, 197, 94, 0.4); color: #bbf7d0; }
    .hb-banner.err { background: rgba(239, 68, 68, 0.15); border: 1px solid rgba(239, 68, 68, 0.4); color: #fecaca; }
    .hb-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 12px; }
    .hb-card { background: rgba(255, 255, 255, 0.05); border: 1px solid rgba(255, 255, 255, 0.1); border-radius: 10px; padding: 14px 16px; }
    .hb-card h3 { margin: 0 0 8px; font-size: 0.85em; text-transform: uppercase; letter-spacing: 0.06em; opacity: 0.72; }
    .hb-card-main { font-size: 1.02em; font-weight: 600; line-height: 1.35; word-break: break-word; }
    .hb-card-meta { margin-top: 6px; font-size: 0.86em; opacity: 0.76; line-height: 1.4; }
    .hb-panel { background: rgba(255, 255, 255, 0.04); border: 1px solid rgba(255, 255, 255, 0.1); border-radius: 10px; padding: 16px; }
    .hb-panel h2 { margin: 0 0 12px; font-size: 1.15em; }
    .hb-table { width: 100%; border-collapse: collapse; font-size: 0.92em; }
    .hb-table th, .hb-table td { text-align: left; padding: 10px 8px; border-bottom: 1px solid rgba(255, 255, 255, 0.08); vertical-align: top; }
    .hb-table th { font-size: 0.8em; text-transform: uppercase; letter-spacing: 0.05em; opacity: 0.7; }
    .hb-tag { display: inline-block; padding: 2px 8px; border-radius: 6px; font-size: 0.82em; font-weight: 600; }
    .hb-tag.opt { background: rgba(34, 197, 94, 0.16); color: #86efac; }
    .hb-tag.chg { background: rgba(0, 164, 220, 0.18); color: #7dd3fc; }
    .hb-tips { display: flex; flex-direction: column; gap: 10px; }
    .hb-tip { border-radius: 8px; padding: 11px 14px; border-left: 4px solid #00a4dc; background: rgba(255, 255, 255, 0.04); }
    .hb-tip.warn { border-left-color: #f59e0b; background: rgba(245, 158, 11, 0.08); }
    .hb-tip.good { border-left-color: #22c55e; background: rgba(34, 197, 94, 0.08); }
    .hb-tip-title { font-weight: 600; margin-bottom: 3px; }
    .hb-tip-detail { font-size: 0.9em; opacity: 0.84; line-height: 1.4; }
  </style>
  <div data-role="content">
    <div class="content-primary">
      <div class="hb-wrap">
        <div class="hb-header">
          <div>
            <h1 class="hb-title">Host Blending</h1>
            <p class="hb-sub" id="hb-archetype">Inspecting host PC for symbiote adaptation...</p>
          </div>
          <div class="hb-actions">
            <span id="hb-status-pill" class="hb-pill">Checking...</span>
            <button is="emby-button" type="button" id="hb-rescan-btn" class="raised button-cancel"><span>Re-scan Host</span></button>
            <button is="emby-button" type="button" id="hb-apply-btn" class="raised button-submit"><span>Blend with Host</span></button>
          </div>
        </div>

        <div id="hb-banner" class="hb-banner"></div>

        <div class="hb-grid" id="hb-hardware-grid"></div>

        <div class="hb-panel">
          <h2>Recommended Server Adaptations</h2>
          <div style="overflow-x:auto;">
            <table class="hb-table">
              <thead>
                <tr>
                  <th style="width:32px;"></th>
                  <th>Setting</th>
                  <th>Current</th>
                  <th>Host Target</th>
                  <th>Status</th>
                  <th>Why for this host</th>
                </tr>
              </thead>
              <tbody id="hb-settings-body"></tbody>
            </table>
          </div>
        </div>

        <div class="hb-panel">
          <h2>Host Notes &amp; Next-Level Tuning</h2>
          <div id="hb-tips-list" class="hb-tips"></div>
        </div>
      </div>
    </div>
  </div>
  <script type="text/javascript">
    (function () {
      'use strict';

      var page = document.getElementById('HostBlendingPage');
      if (!page || page.dataset.hbInitialized === '1') {
        return;
      }
      page.dataset.hbInitialized = '1';

      var archetypeEl = document.getElementById('hb-archetype');
      var statusPillEl = document.getElementById('hb-status-pill');
      var bannerEl = document.getElementById('hb-banner');
      var hardwareGridEl = document.getElementById('hb-hardware-grid');
      var settingsBodyEl = document.getElementById('hb-settings-body');
      var tipsListEl = document.getElementById('hb-tips-list');
      var rescanBtnEl = document.getElementById('hb-rescan-btn');
      var applyBtnEl = document.getElementById('hb-apply-btn');

      var latestReport = null;

      function pick(obj, pascal, camel) {
        if (!obj) { return undefined; }
        return obj[pascal] !== undefined ? obj[pascal] : obj[camel];
      }

      function formatGiB(bytes) {
        if (!bytes || bytes <= 0) { return '0 GiB'; }
        return (bytes / (1024 * 1024 * 1024)).toFixed(1) + ' GiB';
      }

      function formatMiB(bytes) {
        if (!bytes || bytes <= 0) { return '0 MiB'; }
        return Math.round(bytes / (1024 * 1024)) + ' MiB';
      }

      function showBanner(msg, ok) {
        if (!msg) {
          bannerEl.className = 'hb-banner';
          bannerEl.textContent = '';
          return;
        }
        bannerEl.className = 'hb-banner show ' + (ok ? 'ok' : 'err');
        bannerEl.textContent = msg;
      }

      function addCard(title, mainText, metaLines) {
        var card = document.createElement('div');
        card.className = 'hb-card';
        var h3 = document.createElement('h3');
        h3.textContent = title;
        var main = document.createElement('div');
        main.className = 'hb-card-main';
        main.textContent = mainText;
        card.appendChild(h3);
        card.appendChild(main);

        (metaLines || []).forEach(function (line) {
          if (!line) { return; }
          var meta = document.createElement('div');
          meta.className = 'hb-card-meta';
          meta.textContent = line;
          card.appendChild(meta);
        });

        hardwareGridEl.appendChild(card);
      }

      function renderReport(report) {
        latestReport = report;
        var status = pick(report, 'SymbioteStatus', 'symbioteStatus') || 'Unknown';
        var archetype = pick(report, 'HostArchetype', 'hostArchetype') || 'Host';
        var isBlended = status === 'Blended';

        archetypeEl.textContent = 'Host Archetype: ' + archetype;
        statusPillEl.textContent = status;
        statusPillEl.className = 'hb-pill ' + (isBlended ? 'blended' : 'needs');

        hardwareGridEl.textContent = '';
        var cpu = pick(report, 'Cpu', 'cpu') || {};
        var physicalCores = pick(cpu, 'PhysicalCores', 'physicalCores') || 0;
        var logicalThreads = pick(cpu, 'LogicalThreads', 'logicalThreads') || 0;
        var isaSummary = pick(cpu, 'IsaSummary', 'isaSummary') || '';
        addCard(
          'CPU Host',
          pick(cpu, 'ModelName', 'modelName') || 'Unknown CPU',
          [
            physicalCores + ' physical cores / ' + logicalThreads + ' threads (' + (pick(cpu, 'Architecture', 'architecture') || '') + ')',
            'ISA: ' + isaSummary
          ]
        );

        var gpus = pick(report, 'Gpus', 'gpus') || [];
        var gpuMain = gpus.length > 0
          ? gpus.map(function (g) { return pick(g, 'Name', 'name'); }).join(' + ')
          : 'No DRM GPU detected';
        var gpuLines = gpus.map(function (g) {
          return (pick(g, 'Card', 'card') || '') + ': ' + (pick(g, 'Notes', 'notes') || '');
        });
        addCard('Graphics / Hardware Encode', gpuMain, gpuLines);

        var mem = pick(report, 'Memory', 'memory') || {};
        var dbBytes = pick(mem, 'DatabaseSizeBytes', 'databaseSizeBytes') || 0;
        var fits = pick(mem, 'DatabaseFitsInMemory', 'databaseFitsInMemory');
        addCard(
          'Memory & Database',
          formatGiB(pick(mem, 'TotalBytes', 'totalBytes')) + ' total (' + formatGiB(pick(mem, 'AvailableBytes', 'availableBytes')) + ' free)',
          [
            'jellyfin.db: ' + formatMiB(dbBytes) + (fits ? ' (fits comfortably in RAM)' : '')
          ]
        );

        var storage = pick(report, 'Storage', 'storage') || {};
        var netCount = pick(storage, 'NetworkMediaMountCount', 'networkMediaMountCount') || 0;
        var codecs = pick(report, 'LibraryCodecs', 'libraryCodecs') || {};
        var sampled = pick(codecs, 'SampledItemCount', 'sampledItemCount') || 0;
        var mpeg4 = pick(codecs, 'Mpeg4Count', 'mpeg4Count') || 0;
        var h264 = pick(codecs, 'H264Count', 'h264Count') || 0;
        var hevc = pick(codecs, 'HevcCount', 'hevcCount') || 0;
        addCard(
          'Storage & Library Profile',
          '/config: ' + (pick(storage, 'ConfigDeviceType', 'configDeviceType') || 'Unknown') + ' · /cache: ' + (pick(storage, 'CacheDeviceType', 'cacheDeviceType') || 'Unknown'),
          [
            netCount > 0 ? (netCount + ' NAS/network media mount(s)') : 'Local media storage',
            sampled > 0 ? ('Sampled ' + sampled + ': ' + h264 + ' H.264, ' + mpeg4 + ' MPEG-4/XviD, ' + hevc + ' HEVC') : 'No scanned video items sampled yet'
          ]
        );

        settingsBodyEl.textContent = '';
        var settings = pick(report, 'Settings', 'settings') || [];
        var hasPending = false;
        settings.forEach(function (s) {
          var key = pick(s, 'Key', 'key') || '';
          var section = pick(s, 'Section', 'section') || '';
          var label = pick(s, 'Label', 'label') || key;
          var cur = pick(s, 'CurrentValue', 'currentValue') || '';
          var rec = pick(s, 'RecommendedValue', 'recommendedValue') || '';
          var optimal = Boolean(pick(s, 'AlreadyOptimal', 'alreadyOptimal'));
          var reason = pick(s, 'Reason', 'reason') || '';
          if (!optimal) { hasPending = true; }

          var tr = document.createElement('tr');

          var tdCheck = document.createElement('td');
          var cb = document.createElement('input');
          cb.type = 'checkbox';
          cb.dataset.hbKey = key;
          cb.checked = !optimal;
          tdCheck.appendChild(cb);

          var tdLabel = document.createElement('td');
          var strong = document.createElement('div');
          strong.style.fontWeight = '600';
          strong.textContent = label;
          var sec = document.createElement('div');
          sec.style.fontSize = '0.8em';
          sec.style.opacity = '0.7';
          sec.textContent = section;
          tdLabel.appendChild(strong);
          tdLabel.appendChild(sec);

          var tdCur = document.createElement('td');
          tdCur.textContent = cur;

          var tdRec = document.createElement('td');
          tdRec.style.fontWeight = '600';
          tdRec.textContent = rec;

          var tdStatus = document.createElement('td');
          var tag = document.createElement('span');
          tag.className = 'hb-tag ' + (optimal ? 'opt' : 'chg');
          tag.textContent = optimal ? 'Optimal' : 'Adjust';
          tdStatus.appendChild(tag);

          var tdReason = document.createElement('td');
          tdReason.style.opacity = '0.84';
          tdReason.textContent = reason;

          tr.appendChild(tdCheck);
          tr.appendChild(tdLabel);
          tr.appendChild(tdCur);
          tr.appendChild(tdRec);
          tr.appendChild(tdStatus);
          tr.appendChild(tdReason);
          settingsBodyEl.appendChild(tr);
        });

        applyBtnEl.disabled = !hasPending;

        tipsListEl.textContent = '';
        var tips = pick(report, 'HostTips', 'hostTips') || [];
        if (tips.length === 0) {
          var none = document.createElement('div');
          none.className = 'hb-tip good';
          none.textContent = 'No host-level issues or extra tuning suggestions detected.';
          tipsListEl.appendChild(none);
        } else {
          tips.forEach(function (tip) {
            var sev = pick(tip, 'Severity', 'severity') || 'info';
            var card = document.createElement('div');
            card.className = 'hb-tip ' + sev;
            var title = document.createElement('div');
            title.className = 'hb-tip-title';
            title.textContent = pick(tip, 'Title', 'title') || '';
            var detail = document.createElement('div');
            detail.className = 'hb-tip-detail';
            detail.textContent = pick(tip, 'Detail', 'detail') || '';
            card.appendChild(title);
            card.appendChild(detail);
            tipsListEl.appendChild(card);
          });
        }
      }

      async function loadReport() {
        rescanBtnEl.disabled = true;
        try {
          var report = await window.ApiClient.getJSON(window.ApiClient.getUrl('System/HostBlending'));
          renderReport(report);
        } catch (err) {
          showBanner('Failed to load Host Blending report.', false);
        } finally {
          rescanBtnEl.disabled = false;
        }
      }

      async function applyBlending() {
        var checkboxes = settingsBodyEl.querySelectorAll('input[type="checkbox"][data-hb-key]');
        var keys = [];
        checkboxes.forEach(function (cb) {
          if (cb.checked && cb.dataset.hbKey) {
            keys.push(cb.dataset.hbKey);
          }
        });
        applyBtnEl.disabled = true;
        showBanner('', true);
        try {
          var report = await window.ApiClient.fetch({
            type: 'POST',
            url: window.ApiClient.getUrl('System/HostBlending/Apply'),
            data: JSON.stringify({ SettingKeys: keys }),
            contentType: 'application/json',
            dataType: 'json',
            headers: { accept: 'application/json' }
          });
          renderReport(report);
          showBanner('Jellyfin settings adapted ("blended") to match this host hardware.', true);
        } catch (err) {
          showBanner('Failed to apply Host Blending settings.', false);
          applyBtnEl.disabled = false;
        }
      }

      rescanBtnEl.addEventListener('click', function () {
        showBanner('', true);
        loadReport();
      });

      applyBtnEl.addEventListener('click', applyBlending);
      page.addEventListener('viewshow', loadReport);
      loadReport();
    }());
  </script>
</div>
""";
    }
}
