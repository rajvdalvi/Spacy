(() => {
  'use strict';

  const CAT_COLORS = {
    video: '#0A84FF',
    image: '#5E5CE6',
    audio: '#30D158',
    archive: '#FF9F0A',
    dev: '#64D2FF',
    docs: '#FF375F',
    other: '#8E8E93'
  };

  const CAT_LABELS = {
    video: 'Video',
    image: 'Images',
    audio: 'Audio',
    archive: 'Archives',
    dev: 'Developer',
    docs: 'Documents',
    other: 'Other'
  };

  const APPLE_SPRING = { type: 'spring', stiffness: 380, damping: 32, mass: 0.9 };
  const SNAPPY_SPRING = { type: 'spring', stiffness: 460, damping: 34, mass: 0.8 };

  const state = {
    view: 'overview',
    settings: {
      themeMode: 'light',
      refractionStrength: 0.78,
      reduceMotion: false,
      minDuplicateMb: 1,
      oneFileSystem: true,
      confirmBeforeTrash: true,
      excludedFolders: ['$Recycle.Bin', 'System Volume Information', 'WinSxS']
    },
    drives: [],
    places: [],
    scanResult: null,
    activePath: '',
    currentNode: null,
    navStack: [],
    selectedCat: 'all',
    selectedPaths: new Map(),
    dupGroups: [],
    junkBuckets: [],
    junkLoaded: false,
    scanning: false,
    inspectorOpen: true,
    pendingConfirm: null,
    ctxItem: null
  };

  const $ = (sel) => document.querySelector(sel);
  const $$ = (sel) => Array.from(document.querySelectorAll(sel));

  function motionEnabled() {
    return !state.settings.reduceMotion &&
      !window.matchMedia('(prefers-reduced-motion: reduce)').matches &&
      window.Motion && typeof window.Motion.animate === 'function';
  }

  function springAnimate(target, keyframes, opts = APPLE_SPRING) {
    if (!target) return;
    if (motionEnabled()) {
      try {
        return window.Motion.animate(target, keyframes, opts);
      } catch { }
    }
    // Instant accessible fallback
    if (keyframes.opacity !== undefined) target.style.opacity = Array.isArray(keyframes.opacity) ? keyframes.opacity.at(-1) : keyframes.opacity;
    if (keyframes.transform !== undefined) target.style.transform = Array.isArray(keyframes.transform) ? keyframes.transform.at(-1) : keyframes.transform;
    if (keyframes.y !== undefined) target.style.transform = `translateY(${Array.isArray(keyframes.y) ? keyframes.y.at(-1) : keyframes.y}px)`;
    if (keyframes.scale !== undefined) target.style.transform = `scale(${Array.isArray(keyframes.scale) ? keyframes.scale.at(-1) : keyframes.scale})`;
  }

  function refreshIcons() {
    if (window.lucide && typeof window.lucide.createIcons === 'function') {
      try { window.lucide.createIcons(); } catch { }
    }
  }

  function post(cmd, payload = {}) {
    if (window.chrome && window.chrome.webview) {
      window.chrome.webview.postMessage({ cmd, ...payload });
    }
  }

  function formatBytes(bytes) {
    if (!bytes || bytes <= 0) return '0 B';
    const units = ['B', 'KB', 'MB', 'GB', 'TB'];
    const i = Math.min(Math.floor(Math.log(bytes) / Math.log(1024)), units.length - 1);
    const val = bytes / Math.pow(1024, i);
    return (i === 0 ? val : val.toFixed(val >= 100 ? 0 : val >= 10 ? 1 : 2)) + ' ' + units[i];
  }

  function escapeHtml(s) {
    return String(s ?? '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  function toast(msg) {
    const stack = $('#toastStack');
    const el = document.createElement('div');
    el.className = 'toast';
    el.textContent = msg;
    stack.appendChild(el);
    springAnimate(el, { opacity: [0, 1], y: [10, 0] }, SNAPPY_SPRING);
    setTimeout(() => {
      springAnimate(el, { opacity: [1, 0], y: [0, 8] }, { duration: 0.18 });
      setTimeout(() => el.remove(), 200);
    }, 2800);
  }

  function setStatus(text, meta = '', busy = false) {
    $('#statusText').textContent = text;
    $('#statusMeta').textContent = meta;
    $('#statusDot').classList.toggle('busy', busy);
  }

  // === THEME & OPTICS ===
  function applyTheme(mode) {
    const valid = ['dark', 'light'].includes(mode) ? mode : 'light';
    state.settings.themeMode = valid;
    document.documentElement.setAttribute('data-theme', valid);
    $$('[data-theme-btn]').forEach((b) => b.classList.toggle('active', b.dataset.themeBtn === valid));
    const sel = $('#setThemeMode');
    if (sel) sel.value = valid;
  }

  function applyOptics() {
    document.body.classList.toggle('reduce-motion', !!state.settings.reduceMotion);
    applyRefraction();
  }

  let glassApplied = false;
  function applyRefraction() {
    if (glassApplied || typeof window.liquidGlass !== 'function') return;
    const raw = Number(state.settings.refractionStrength);
    const pct = Number.isFinite(raw) ? (raw <= 1 ? raw * 100 : raw) : 85;
    const strength = Math.max(0.2, Math.min(1, pct / 100));
    const scale = Math.round(14 + strength * 16);
    try {
      window.liquidGlass('#quickThemeSwitch', { scale, chroma: 1.4, border: 0.12, blur: 16, saturate: 1.8, radius: 10 });
      glassApplied = true;
    } catch { }
  }

  // === NAVIGATION ===
  function moveNavIndicator() {
    const activeBtn = $('.nav-item.active');
    const indicator = $('#navIndicator');
    if (!activeBtn || !indicator) return;
    springAnimate(indicator, { y: activeBtn.offsetTop }, SNAPPY_SPRING);
    indicator.style.height = `${activeBtn.offsetHeight}px`;
  }

  function switchView(viewName) {
    const target = $(`#view-${viewName}`);
    if (!target) return;
    state.view = viewName;
    $$('.nav-item').forEach((btn) => btn.classList.toggle('active', btn.dataset.view === viewName));
    $$('.view').forEach((v) => v.classList.toggle('active', v === target));
    requestAnimationFrame(moveNavIndicator);

    springAnimate(target, { opacity: [0, 1], y: [8, 0] }, APPLE_SPRING);

    if (viewName === 'explorer' && state.currentNode) {
      requestAnimationFrame(() => renderExplorer());
    }
    if (viewName === 'junk' && !state.junkLoaded) {
      post('scan_junk');
    }
  }

  // === CONTEXT MENU ===
  function showContextMenu(x, y, item) {
    state.ctxItem = item;
    const menu = $('#contextMenu');
    menu.classList.remove('hidden');
    const mx = Math.min(x, window.innerWidth - 210);
    const my = Math.min(y, window.innerHeight - 175);
    menu.style.left = `${mx}px`;
    menu.style.top = `${my}px`;
    springAnimate(menu, { opacity: [0, 1], scale: [0.95, 1] }, SNAPPY_SPRING);
  }

  function hideContextMenu() {
    $('#contextMenu').classList.add('hidden');
    state.ctxItem = null;
  }

  // === SELECTION DOCK & TRASH ===
  function toggleSelectPath(path, sizeBytes, checked) {
    if (checked) state.selectedPaths.set(path, sizeBytes || 0);
    else state.selectedPaths.delete(path);
    updateSelectionDock();
  }

  function clearSelection() {
    state.selectedPaths.clear();
    $$('.row-check').forEach((c) => { c.checked = false; });
    updateSelectionDock();
  }

  function updateSelectionDock() {
    const dock = $('#selectionDock');
    const count = state.selectedPaths.size;
    if (count === 0) {
      dock.classList.add('hidden');
      return;
    }
    let total = 0;
    for (const v of state.selectedPaths.values()) total += v;
    $('#dockCount').textContent = `${count} ${count === 1 ? 'item' : 'items'}`;
    $('#dockSize').textContent = formatBytes(total);
    const wasHidden = dock.classList.contains('hidden');
    dock.classList.remove('hidden');
    if (wasHidden) {
      springAnimate(dock, { opacity: [0, 1], y: [14, 0] }, SNAPPY_SPRING);
    }
  }

  function confirmTrash(paths, totalBytes, labelOverride = null) {
    if (!paths.length) return;
    if (!state.settings.confirmBeforeTrash) {
      post('trash_paths', { paths });
      return;
    }
    $('#modalTitle').textContent = `Move ${paths.length} ${paths.length === 1 ? 'Item' : 'Items'} to Recycle Bin?`;
    $('#modalBody').textContent = labelOverride || `This safely moves ${formatBytes(totalBytes)} to your Windows Recycle Bin so items remain recoverable.`;
    state.pendingConfirm = () => post('trash_paths', { paths });
    $('#confirmModal').classList.remove('hidden');
    springAnimate($('#modalSheet'), { opacity: [0, 1], scale: [0.95, 1] }, SNAPPY_SPRING);
  }

  // === OVERVIEW ===
  function renderDrives() {
    const grid = $('#drivesGrid');
    grid.innerHTML = '';
    for (const d of state.drives) {
      const card = document.createElement('button');
      card.type = 'button';
      card.className = 'drive-card';
      const pct = Math.round(d.usedPercent || 0);
      card.innerHTML = `
        <div class="drive-head">
          <div class="drive-name">${escapeHtml(d.label ? `${d.label} (${d.name})` : d.name)}</div>
          <div class="drive-pct mono">${pct}%</div>
        </div>
        <div class="drive-bar-track">
          <div class="drive-bar-fill ${pct >= 85 ? 'high' : ''}" style="width:${pct}%"></div>
        </div>
        <div class="drive-meta mono">
          <span>${formatBytes(d.usedBytes)} used</span>
          <span>${formatBytes(d.freeBytes)} free</span>
        </div>
      `;
      card.addEventListener('click', () => startScan(d.path));
      grid.appendChild(card);
    }
  }

  function renderPlaces() {
    const list = $('#placesList');
    list.innerHTML = '';
    for (const p of state.places) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'place-btn';
      btn.title = p.path;
      btn.innerHTML = `<i data-lucide="folder"></i><span>${escapeHtml(p.name)}</span>`;
      btn.addEventListener('click', () => startScan(p.path));
      list.appendChild(btn);
    }
    refreshIcons();
  }

  function startScan(path) {
    if (!path) return;
    window.__spacyScanDone = false;
    state.activePath = path;
    state.scanning = true;
    $('#scanBanner').classList.remove('hidden');
    $('#btnCancelScan').classList.remove('hidden');
    $('#scanProgressStats').textContent = `Indexing ${path}`;
    $('#scanProgressPath').textContent = 'Analyzing folder hierarchy and weights...';
    setStatus('Indexing...', path, true);
    post('scan_path', { path });
  }

  function renderOverviewSnapshot() {
    const res = state.scanResult;
    if (!res) return;

    $('#summaryRootTitle').textContent = res.rootPath;
    $('#btnOpenTreemap').classList.remove('hidden');
    $('#metricBytes').textContent = formatBytes(res.totalBytes);
    $('#metricFiles').textContent = res.totalFiles.toLocaleString();
    $('#metricFolders').textContent = res.totalFolders.toLocaleString();
    const sec = Math.max((res.elapsedMs || 1) / 1000, 0.001);
    const fps = Math.round((res.totalFiles || 0) / sec);
    $('#metricTime').textContent = (res.elapsedMs < 1000 ? `${res.elapsedMs} ms` : `${sec.toFixed(2)} s`) + (fps > 0 ? ` · ${fps.toLocaleString()}/s` : '');

    const bar = $('#overviewCatBar');
    const legend = $('#overviewCatLegend');
    bar.innerHTML = '';
    legend.innerHTML = '';

    const total = Math.max(res.totalBytes, 1);
    for (const cat of (res.categories || [])) {
      const pct = (cat.bytes / total) * 100;
      if (pct <= 0.1) continue;
      const color = CAT_COLORS[cat.key] || CAT_COLORS.other;

      const seg = document.createElement('div');
      seg.className = 'cat-seg';
      seg.style.width = `${pct.toFixed(2)}%`;
      seg.style.background = color;
      seg.title = `${cat.label}: ${formatBytes(cat.bytes)}`;
      bar.appendChild(seg);

      const chip = document.createElement('div');
      chip.className = 'legend-chip';
      chip.innerHTML = `<span class="legend-dot" style="background:${color}"></span><span>${escapeHtml(cat.label)} · <strong class="mono">${formatBytes(cat.bytes)}</strong></span>`;
      legend.appendChild(chip);
    }

    const list = $('#overviewLargestList');
    list.innerHTML = '';
    const top = (res.largestFiles || []).slice(0, 6);
    if (!top.length) {
      list.innerHTML = '<div class="empty-inline">No files indexed in this folder.</div>';
      return;
    }
    for (const item of top) {
      const row = document.createElement('div');
      row.className = 'compact-row';
      row.title = item.path;
      row.innerHTML = `
        <span class="compact-row-name">${escapeHtml(item.name)}</span>
        <span class="compact-row-size mono">${formatBytes(item.sizeBytes)}</span>
      `;
      row.addEventListener('click', () => post('reveal', { path: item.path }));
      row.addEventListener('contextmenu', (e) => {
        e.preventDefault();
        showContextMenu(e.clientX, e.clientY, item);
      });
      list.appendChild(row);
    }
  }

  // === SQUARIFIED TREEMAP ===
  function squarify(items, x, y, w, h) {
    const rects = [];
    const total = items.reduce((s, it) => s + it.val, 0);
    if (total <= 0 || w <= 2 || h <= 2) return rects;

    const scale = (w * h) / total;
    const scaled = items.map((it) => ({ ...it, area: it.val * scale }));

    function worst(row, side) {
      if (!row.length) return Infinity;
      let sum = 0, max = 0, min = Infinity;
      for (const r of row) {
        sum += r.area;
        if (r.area > max) max = r.area;
        if (r.area < min) min = r.area;
      }
      const s2 = side * side;
      return Math.max((s2 * max) / (sum * sum), (sum * sum) / (s2 * min));
    }

    let rx = x, ry = y, rw = w, rh = h;
    let remaining = [...scaled];

    while (remaining.length > 0) {
      const side = Math.min(rw, rh);
      const horizontal = rw >= rh;
      let row = [remaining[0]];
      remaining.shift();

      while (remaining.length > 0) {
        const next = remaining[0];
        if (worst([...row, next], side) <= worst(row, side)) {
          row.push(next);
          remaining.shift();
        } else {
          break;
        }
      }

      const rowArea = row.reduce((s, r) => s + r.area, 0);
      const thickness = side > 0 ? rowArea / side : 0;

      if (horizontal) {
        let cy = ry;
        for (const r of row) {
          const itemH = thickness > 0 ? r.area / thickness : 0;
          rects.push({ item: r.node, x: rx, y: cy, w: thickness, h: itemH });
          cy += itemH;
        }
        rx += thickness;
        rw -= thickness;
      } else {
        let cx = rx;
        for (const r of row) {
          const itemW = thickness > 0 ? r.area / thickness : 0;
          rects.push({ item: r.node, x: cx, y: ry, w: itemW, h: thickness });
          cx += itemW;
        }
        ry += thickness;
        rh -= thickness;
      }
    }
    return rects;
  }

  function renderExplorer() {
    const node = state.currentNode;
    if (!node) {
      $('#treemapEmpty').classList.remove('hidden');
      $('#treemapCanvas').innerHTML = '';
      $('#explorerRows').innerHTML = '';
      return;
    }
    $('#treemapEmpty').classList.add('hidden');
    renderBreadcrumbs();
    renderTreemap();
    renderExplorerList(node);
  }

  function renderBreadcrumbs() {
    const bc = $('#treemapBreadcrumbs');
    bc.innerHTML = '';
    state.navStack.forEach((n, idx) => {
      if (idx > 0) {
        const sep = document.createElement('span');
        sep.className = 'crumb-sep';
        sep.textContent = '›';
        bc.appendChild(sep);
      }
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'crumb-btn' + (idx === state.navStack.length - 1 ? ' current' : '');
      btn.textContent = n.name || n.path;
      btn.addEventListener('click', () => {
        state.navStack = state.navStack.slice(0, idx + 1);
        state.currentNode = n;
        renderExplorer();
      });
      bc.appendChild(btn);
    });
  }

  function renderTreemap() {
    const canvas = $('#treemapCanvas');
    const node = state.currentNode;
    if (!node || !canvas) return;
    canvas.innerHTML = '';

    const rect = canvas.getBoundingClientRect();
    const width = Math.max(rect.width, 400);
    const height = Math.max(rect.height, 340);

    const children = (node.children || []).filter((c) => c.sizeBytes > 0).slice(0, 64);
    if (!children.length) {
      canvas.innerHTML = '<div class="empty-inline" style="padding:28px;">This folder contains no sized items.</div>';
      return;
    }

    const total = Math.max(node.sizeBytes, 1);
    const rects = squarify(
      children.map((c) => ({ val: c.sizeBytes, node: c })),
      2, 2, width - 4, height - 4
    );

    const tooltip = $('#treemapTooltip');
    rects.forEach((r, idx) => {
      if (r.w < 3 || r.h < 3) return;
      const tile = document.createElement('div');
      tile.className = 'tm-tile';
      const pad = 1.5;
      tile.style.left = `${(r.x + pad).toFixed(1)}px`;
      tile.style.top = `${(r.y + pad).toFixed(1)}px`;
      tile.style.width = `${Math.max(2, r.w - pad * 2).toFixed(1)}px`;
      tile.style.height = `${Math.max(2, r.h - pad * 2).toFixed(1)}px`;

      const catKey = r.item.isDir ? dominantCategory(r.item) : (r.item.category || 'other');
      const baseColor = CAT_COLORS[catKey] || CAT_COLORS.other;
      tile.style.background = r.item.isDir
        ? `linear-gradient(160deg, ${baseColor}D9, ${baseColor}88)`
        : `linear-gradient(160deg, ${baseColor}EE, ${baseColor}A8)`;

      if (r.w >= 70 && r.h >= 34) {
        tile.innerHTML = `
          <div class="tm-label">${escapeHtml(r.item.name)}</div>
          ${r.h >= 48 ? `<div class="tm-size">${formatBytes(r.item.sizeBytes)}</div>` : ''}
        `;
      }

      if (idx < 18 && motionEnabled()) {
        springAnimate(tile, { opacity: [0, 1], scale: [0.96, 1] }, { ...SNAPPY_SPRING, delay: idx * 0.012 });
      }

      tile.addEventListener('mouseenter', (ev) => {
        $('#tipName').textContent = r.item.name;
        $('#tipSize').textContent = formatBytes(r.item.sizeBytes);
        const pct = ((r.item.sizeBytes / total) * 100).toFixed(1);
        $('#tipShare').textContent = `${pct}% · ${r.item.isDir ? 'Folder' : CAT_LABELS[catKey] || 'File'}`;
        $('#tipPath').textContent = r.item.path;
        tooltip.classList.remove('hidden');
        moveTooltip(ev);
      });
      tile.addEventListener('mousemove', moveTooltip);
      tile.addEventListener('mouseleave', () => tooltip.classList.add('hidden'));
      tile.addEventListener('click', () => {
        tooltip.classList.add('hidden');
        if (r.item.isDir && r.item.children && r.item.children.length) {
          state.navStack.push(r.item);
          state.currentNode = r.item;
          renderExplorer();
        } else {
          post('reveal', { path: r.item.path });
        }
      });
      tile.addEventListener('contextmenu', (e) => {
        e.preventDefault();
        tooltip.classList.add('hidden');
        showContextMenu(e.clientX, e.clientY, r.item);
      });
      canvas.appendChild(tile);
    });
  }

  function moveTooltip(ev) {
    const tooltip = $('#treemapTooltip');
    const pad = 14;
    const x = Math.min(ev.clientX + pad, window.innerWidth - 325);
    const y = Math.min(ev.clientY + pad, window.innerHeight - 105);
    tooltip.style.left = `${x}px`;
    tooltip.style.top = `${y}px`;
  }

  function dominantCategory(node) {
    if (!node.isDir) return node.category || 'other';
    if (!node.children || !node.children.length) return 'other';
    const top = node.children[0];
    return top.isDir ? dominantCategory(top) : (top.category || 'other');
  }

  function createItemRow(item, subtitleText = null) {
    const cat = item.isDir ? dominantCategory(item) : (item.category || 'other');
    const color = CAT_COLORS[cat] || CAT_COLORS.other;
    const row = document.createElement('div');
    row.className = 'item-row';

    const checked = state.selectedPaths.has(item.path);
    row.innerHTML = `
      <input type="checkbox" class="row-check" ${checked ? 'checked' : ''} aria-label="Select item">
      <span class="row-dot" style="background:${color}"></span>
      <div class="row-main">
        <div class="row-name">${escapeHtml(item.name)}</div>
        <div class="row-sub mono">${escapeHtml(subtitleText || (item.isDir ? `${(item.fileCount || 0).toLocaleString()} items` : item.path))}</div>
      </div>
      <div class="row-size mono">${formatBytes(item.sizeBytes)}</div>
      <div class="row-actions">
        <button class="icon-mini" data-act="reveal" title="Reveal in Explorer" type="button"><i data-lucide="folder-open"></i></button>
        <button class="icon-mini danger" data-act="trash" title="Move to Recycle Bin" type="button"><i data-lucide="trash-2"></i></button>
      </div>
    `;

    row.querySelector('.row-check').addEventListener('change', (e) => {
      toggleSelectPath(item.path, item.sizeBytes, e.target.checked);
    });
    row.querySelector('.row-main').addEventListener('click', () => {
      if (item.isDir && item.children && item.children.length) {
        state.navStack.push(item);
        state.currentNode = item;
        renderExplorer();
      } else {
        post('reveal', { path: item.path });
      }
    });
    row.addEventListener('contextmenu', (e) => {
      e.preventDefault();
      showContextMenu(e.clientX, e.clientY, item);
    });
    row.querySelector('[data-act="reveal"]').addEventListener('click', (e) => {
      e.stopPropagation();
      post('reveal', { path: item.path });
    });
    row.querySelector('[data-act="trash"]').addEventListener('click', (e) => {
      e.stopPropagation();
      confirmTrash([item.path], item.sizeBytes);
    });

    return row;
  }

  function renderExplorerList(node) {
    const container = $('#explorerRows');
    container.innerHTML = '';
    const children = node.children || [];
    $('#explorerCount').textContent = `${children.length} items`;
    for (const c of children.slice(0, 120)) {
      container.appendChild(createItemRow(c));
    }
    refreshIcons();
  }

  // === CATEGORIES ===
  function renderCategories() {
    const res = state.scanResult;
    const rail = $('#categoryCardsGrid');
    const rows = $('#categoryFilesRows');

    rail.innerHTML = '';
    rows.innerHTML = '';

    if (!res) {
      rows.innerHTML = '<div class="empty-state"><i data-lucide="pie-chart" class="empty-ico"></i><h3>No Scan Active</h3><p>Scan a drive or folder first to inspect category breakdown.</p></div>';
      refreshIcons();
      return;
    }

    const cats = res.categories || [];
    const allItem = document.createElement('button');
    allItem.type = 'button';
    allItem.className = 'cat-rail-item' + (state.selectedCat === 'all' ? ' active' : '');
    allItem.innerHTML = `
      <div class="cat-rail-top">
        <span class="cat-rail-name"><span class="row-dot" style="background:var(--accent)"></span>All Categories</span>
        <span class="cat-rail-bytes mono">${formatBytes(res.totalBytes)}</span>
      </div>
      <div class="cat-rail-track"><div class="cat-rail-fill" style="width:100%;background:var(--accent)"></div></div>
      <div class="cat-rail-sub mono">${res.totalFiles.toLocaleString()} files · 100%</div>
    `;
    allItem.addEventListener('click', () => {
      state.selectedCat = 'all';
      renderCategories();
    });
    rail.appendChild(allItem);

    const totalBytes = Math.max(res.totalBytes, 1);
    for (const c of cats) {
      const color = CAT_COLORS[c.key] || CAT_COLORS.other;
      const pct = ((c.bytes / totalBytes) * 100).toFixed(1);
      const item = document.createElement('button');
      item.type = 'button';
      item.className = 'cat-rail-item' + (state.selectedCat === c.key ? ' active' : '');
      item.innerHTML = `
        <div class="cat-rail-top">
          <span class="cat-rail-name"><span class="row-dot" style="background:${color}"></span>${escapeHtml(c.label)}</span>
          <span class="cat-rail-bytes mono">${formatBytes(c.bytes)}</span>
        </div>
        <div class="cat-rail-track"><div class="cat-rail-fill" style="width:${Math.max(2, Number(pct))}%;background:${color}"></div></div>
        <div class="cat-rail-sub mono">${c.count.toLocaleString()} files · ${pct}%</div>
      `;
      item.addEventListener('click', () => {
        state.selectedCat = c.key;
        renderCategories();
      });
      rail.appendChild(item);
    }

    let files = [];
    if (state.selectedCat === 'all') {
      files = res.largestFiles || [];
      $('#catPanelTitle').textContent = 'Largest Files Across All Categories';
    } else {
      const found = cats.find((c) => c.key === state.selectedCat);
      files = found ? (found.topFiles || []) : [];
      $('#catPanelTitle').textContent = found ? `${found.label} — Heaviest Files` : 'Files';
    }

    $('#catPanelCount').textContent = `${files.length} items`;
    if (!files.length) {
      rows.innerHTML = '<div class="empty-inline">No files matched this category.</div>';
      return;
    }
    for (const f of files) {
      rows.appendChild(createItemRow(f, f.path));
    }
    refreshIcons();
  }

  // === DUPLICATES ===
  function renderDuplicates() {
    const container = $('#dupGroupsList');
    const groups = state.dupGroups || [];
    container.innerHTML = '';

    $('#btnSelectDupCopies').disabled = groups.length === 0;
    const badge = $('#badgeDups');
    if (groups.length > 0) {
      badge.textContent = String(groups.length);
      badge.classList.remove('hidden');
    } else {
      badge.classList.add('hidden');
    }

    if (!groups.length) {
      container.innerHTML = '<div class="empty-state"><i data-lucide="copy" class="empty-ico"></i><h3>Locate Exact File Copies</h3><p>Run duplicate analysis on your active folder to recover wasted bytes safely.</p></div>';
      refreshIcons();
      return;
    }

    for (const g of groups) {
      const card = document.createElement('div');
      card.className = 'dup-group-card';
      card.innerHTML = `
        <div class="dup-group-head">
          <div>
            <strong>${g.files.length} identical copies</strong>
            <span class="mono" style="color:var(--ink-dim);font-size:11.5px;margin-left:8px;">${formatBytes(g.sizeEach)} each</span>
          </div>
          <span class="dup-waste-badge mono">Wasting ${formatBytes(g.wastedBytes)}</span>
        </div>
      `;
      for (const f of g.files) {
        const fakeItem = { name: f.name, path: f.path, isDir: false, sizeBytes: g.sizeEach, category: 'other' };
        card.appendChild(createItemRow(fakeItem, f.directory));
      }
      container.appendChild(card);
    }
    refreshIcons();
  }

  // === JUNK & CACHES ===
  function renderJunk() {
    const list = $('#junkGrid');
    list.innerHTML = '';
    const buckets = state.junkBuckets || [];

    let totalB = 0, safeB = 0, totalFiles = 0;
    for (const b of buckets) {
      totalB += b.bytes || 0;
      totalFiles += b.fileCount || 0;
      if (b.safeAutoClean) safeB += b.bytes || 0;
    }
    $('#junkTotalBytes').textContent = formatBytes(totalB);
    $('#junkSafeBytes').textContent = formatBytes(safeB);
    $('#junkTotalFiles').textContent = totalFiles.toLocaleString();

    for (const b of buckets) {
      const row = document.createElement('div');
      row.className = 'junk-row';
      row.innerHTML = `
        <div class="junk-row-info">
          <div class="junk-row-title-wrap">
            <span class="junk-title">${escapeHtml(b.title)}</span>
            <span class="junk-badge ${b.safeAutoClean ? '' : 'review'}">${b.safeAutoClean ? 'Safe Clean' : 'Review'}</span>
          </div>
          <div class="junk-sub mono" title="${escapeHtml(b.subtitle)}">${escapeHtml(b.subtitle)}</div>
        </div>
        <div class="junk-row-right">
          <div class="junk-metrics">
            <div class="junk-bytes mono">${formatBytes(b.bytes)}</div>
            <div class="junk-count mono">${b.fileCount.toLocaleString()} items</div>
          </div>
          <button class="glass-btn secondary compact" ${b.bytes <= 0 ? 'disabled' : ''} type="button">Clean</button>
        </div>
      `;
      row.querySelector('button').addEventListener('click', () => post('clean_junk', { key: b.key }));
      list.appendChild(row);
    }
  }

  // === SETTINGS ===
  function populateSettings() {
    const s = state.settings;
    $('#setThemeMode').value = ['dark', 'light'].includes(s.themeMode) ? s.themeMode : 'light';
    const rawRef = Number(s.refractionStrength ?? 85);
    const refPct = Math.round(rawRef <= 1 ? rawRef * 100 : rawRef);
    $('#setRefraction').value = String(refPct);
    $('#setRefractionVal').textContent = `${refPct}%`;
    $('#setReduceMotion').checked = !!s.reduceMotion;
    $('#setMinDupMb').value = String(s.minDuplicateMb ?? 1);
    $('#setOneFileSystem').checked = s.oneFileSystem !== false;
    $('#setConfirmTrash').checked = s.confirmBeforeTrash !== false;
    $('#setExcludedFolders').value = (s.excludedFolders || []).join(', ');
  }

  function gatherAndSaveSettings() {
    state.settings.themeMode = $('#setThemeMode').value;
    state.settings.refractionStrength = Math.round(parseFloat($('#setRefraction').value) || 85);
    state.settings.reduceMotion = $('#setReduceMotion').checked;
    state.settings.minDuplicateMb = parseFloat($('#setMinDupMb').value) || 1;
    state.settings.oneFileSystem = $('#setOneFileSystem').checked;
    state.settings.confirmBeforeTrash = $('#setConfirmTrash').checked;
    state.settings.excludedFolders = $('#setExcludedFolders').value
      .split(',')
      .map((x) => x.trim())
      .filter(Boolean);

    applyTheme(state.settings.themeMode);
    applyOptics();
    post('save_settings', { settings: state.settings });
    toast('Preferences saved');
  }

  // === WIRE EVENTS & SPRING FEEDBACK ===
  function bindUI() {
    document.addEventListener('mousedown', (e) => {
      if (!e.target.closest('#contextMenu')) hideContextMenu();
      if (e.button !== 0) return;
      if (e.target.closest('button, input, select, .nav-item, .drive-card')) return;
      if (e.target.closest('[data-drag]')) post('drag_window');
    });

    // Tactile spring press micro-interaction on buttons
    document.addEventListener('pointerdown', (e) => {
      const btn = e.target.closest('.glass-btn, .drive-card');
      if (btn && !btn.disabled) springAnimate(btn, { scale: 0.97 }, SNAPPY_SPRING);
    });
    document.addEventListener('pointerup', (e) => {
      const btn = e.target.closest('.glass-btn, .drive-card');
      if (btn) springAnimate(btn, { scale: 1 }, SNAPPY_SPRING);
    });

    // Keyboard shortcuts
    document.addEventListener('keydown', (e) => {
      if (e.key === 'Escape') {
        hideContextMenu();
        if (!$('#confirmModal').classList.contains('hidden')) {
          state.pendingConfirm = null;
          $('#confirmModal').classList.add('hidden');
          return;
        }
      }
      if ((e.key === 'Backspace' || e.key === 'Escape') && state.view === 'explorer' && state.navStack.length > 1) {
        state.navStack.pop();
        state.currentNode = state.navStack[state.navStack.length - 1];
        renderExplorer();
      }
      if (e.ctrlKey && e.key >= '1' && e.key <= '6') {
        const views = ['overview', 'explorer', 'categories', 'duplicates', 'junk', 'settings'];
        switchView(views[Number(e.key) - 1]);
      }
    });

    // Context menu actions
    $$('#contextMenu [data-ctx]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const item = state.ctxItem;
        const act = btn.dataset.ctx;
        hideContextMenu();
        if (!item) return;
        if (act === 'open') post('open_item', { path: item.path });
        else if (act === 'reveal') post('reveal', { path: item.path });
        else if (act === 'copy') {
          post('copy_path', { path: item.path });
          toast('Path copied to clipboard');
        } else if (act === 'trash') {
          confirmTrash([item.path], item.sizeBytes || 0);
        }
      });
    });

    $('#btnWinMin').addEventListener('click', () => post('win_min'));
    $('#btnWinMax').addEventListener('click', () => post('win_max'));
    $('#btnWinClose').addEventListener('click', () => post('win_close'));

    $$('.nav-item').forEach((btn) => btn.addEventListener('click', () => switchView(btn.dataset.view)));
    $$('[data-goto]').forEach((btn) => btn.addEventListener('click', () => switchView(btn.dataset.goto)));

    $$('[data-theme-btn]').forEach((btn) => {
      btn.addEventListener('click', () => {
        applyTheme(btn.dataset.themeBtn);
        post('save_settings', { settings: state.settings });
      });
    });

    $('#btnPickFolder').addEventListener('click', () => post('browse_folder'));
    $('#btnCancelScan').addEventListener('click', () => post('cancel_scan'));
    $('#btnOpenTreemap').addEventListener('click', () => switchView('explorer'));
    $('#btnQuickJunk').addEventListener('click', () => {
      switchView('junk');
      post('scan_junk');
    });

    $('#btnTreemapUp').addEventListener('click', () => {
      if (state.navStack.length > 1) {
        state.navStack.pop();
        state.currentNode = state.navStack[state.navStack.length - 1];
        renderExplorer();
      }
    });

    $('#btnToggleInspector').addEventListener('click', () => {
      state.inspectorOpen = !state.inspectorOpen;
      $('#explorerSplit').classList.toggle('inspector-hidden', !state.inspectorOpen);
      requestAnimationFrame(() => renderTreemap());
    });

    $('#btnRescanCurrent').addEventListener('click', () => {
      if (state.activePath) startScan(state.activePath);
    });

    $('#btnRunDuplicates').addEventListener('click', () => {
      const target = state.activePath || (state.places[0] && state.places[0].path);
      if (!target) return toast('Select a folder first');
      $('#dupProgressCard').classList.remove('hidden');
      $('#dupProgressBar').style.width = '10%';
      post('scan_duplicates', { path: target });
    });

    $('#btnSelectDupCopies').addEventListener('click', () => {
      let picked = 0;
      for (const g of state.dupGroups) {
        const sorted = [...g.files].sort((a, b) => (b.modifiedMs || 0) - (a.modifiedMs || 0));
        for (let i = 1; i < sorted.length; i++) {
          state.selectedPaths.set(sorted[i].path, g.sizeEach);
          picked++;
        }
      }
      renderDuplicates();
      updateSelectionDock();
      toast(`Selected ${picked} duplicate copies (kept newest originals)`);
    });

    $('#btnRescanJunk').addEventListener('click', () => post('scan_junk'));
    $('#btnCleanAllSafe').addEventListener('click', () => {
      const safe = state.junkBuckets.filter((b) => b.safeAutoClean && b.bytes > 0);
      if (!safe.length) return toast('All safe caches are already clean');
      safe.forEach((b) => post('clean_junk', { key: b.key }));
    });

    $('#btnClearSelection').addEventListener('click', clearSelection);
    $('#btnTrashSelected').addEventListener('click', () => {
      const paths = Array.from(state.selectedPaths.keys());
      let total = 0;
      for (const v of state.selectedPaths.values()) total += v;
      confirmTrash(paths, total);
    });

    $('#btnModalCancel').addEventListener('click', () => {
      state.pendingConfirm = null;
      $('#confirmModal').classList.add('hidden');
    });
    $('#btnModalConfirm').addEventListener('click', () => {
      const fn = state.pendingConfirm;
      state.pendingConfirm = null;
      $('#confirmModal').classList.add('hidden');
      if (fn) fn();
    });

    $('#setRefraction').addEventListener('input', (e) => {
      $('#setRefractionVal').textContent = `${Math.round(parseFloat(e.target.value) || 0)}%`;
    });
    $('#setThemeMode').addEventListener('change', (e) => applyTheme(e.target.value));
    $('#btnSaveSettings').addEventListener('click', gatherAndSaveSettings);

    window.addEventListener('resize', () => {
      moveNavIndicator();
      if (state.view === 'explorer' && state.currentNode) renderTreemap();
    });
  }

  // === HOST MESSAGE DISPATCH ===
  function bindHostEvents() {
    if (!window.chrome || !window.chrome.webview) return;
    window.chrome.webview.addEventListener('message', (ev) => {
      const msg = ev.data;
      if (!msg || !msg.type) return;
      const d = msg.payload || msg.data || {};

      switch (msg.type) {
        case 'init_data':
          if (d.settings) state.settings = { ...state.settings, ...d.settings };
          state.drives = d.drives || [];
          state.places = d.places || [];
          applyTheme(state.settings.themeMode);
          applyOptics();
          if (d.insights) {
            const box = $('#overviewInsightsList');
            if (box) {
              const items = [];
              if (d.insights.hibernationBytes > 0) {
                items.push(`<div class="compact-row"><div class="compact-row-main"><span class="compact-name">Hibernation File (hiberfil.sys)</span><span class="compact-sub">Windows sleep state reserved space</span></div><span class="compact-size mono">${formatBytes(d.insights.hibernationBytes)}</span></div>`);
              }
              const games = (d.insights.steamGames || []).sort((a, b) => (b.sizeBytes || 0) - (a.sizeBytes || 0)).slice(0, 6);
              for (const g of games) {
                items.push(`<div class="compact-row" data-reveal-path="${escapeHtml(g.path)}" style="cursor:pointer" title="Click to reveal in Explorer"><div class="compact-row-main"><span class="compact-name">${escapeHtml(g.name)}</span><span class="compact-sub">Steam Game</span></div><span class="compact-size mono">${formatBytes(g.sizeBytes)}</span></div>`);
              }
              box.innerHTML = items.length ? items.join('') : '<div class="empty-inline">No large hibernation file or Steam libraries detected.</div>';
              box.querySelectorAll('[data-reveal-path]').forEach(el => {
                el.addEventListener('click', () => post('reveal', { path: el.dataset.revealPath }));
              });
            }
          }
          populateSettings();
          renderDrives();
          renderPlaces();
          requestAnimationFrame(moveNavIndicator);
          break;

        case 'folder_picked':
          if (d.path) startScan(d.path);
          break;

        case 'scan_progress':
          $('#scanProgressStats').textContent = `${(d.files || 0).toLocaleString()} files · ${formatBytes(d.bytes || 0)}`;
          $('#scanProgressPath').textContent = d.path || '';
          break;

        case 'scan_complete':
          state.scanning = false;
          state.scanResult = d;
          state.activePath = d.rootPath;
          state.currentNode = d.rootNode;
          state.navStack = d.rootNode ? [d.rootNode] : [];
          $('#scanBanner').classList.add('hidden');
          $('#btnCancelScan').classList.add('hidden');
          setStatus(`Indexed ${d.rootPath}`, `${formatBytes(d.totalBytes)} · ${d.elapsedMs} ms`, false);
          renderOverviewSnapshot();
          renderCategories();
          if (state.view === 'explorer') renderExplorer();
          window.__spacyScanDone = true;
          break;

        case 'scan_cancelled':
          state.scanning = false;
          $('#scanBanner').classList.add('hidden');
          $('#btnCancelScan').classList.add('hidden');
          setStatus('Scan cancelled', '', false);
          break;

        case 'ipc_error':
          state.scanning = false;
          $('#scanBanner').classList.add('hidden');
          $('#btnCancelScan').classList.add('hidden');
          setStatus('Operation failed', d.message || '', false);
          toast(d.message || 'Operation failed');
          window.__spacyScanDone = true;
          window.__spacyDupDone = true;
          break;
          state.scanning = false;
          $('#scanBanner').classList.add('hidden');
          $('#btnCancelScan').classList.add('hidden');
          setStatus('Scan cancelled', '', false);
          break;

        case 'dup_progress':
          $('#dupProgressMsg').textContent = d.message || 'Scanning...';
          $('#dupProgressBar').style.width = `${Math.min(100, d.percent || 0)}%`;
          break;

        case 'dup_complete':
          $('#dupProgressCard').classList.add('hidden');
          state.dupGroups = d.groups || [];
          renderDuplicates();
          setStatus(`Found ${state.dupGroups.length} duplicate groups`, '', false);
          window.__spacyDupDone = true;
          break;

        case 'junk_complete':
          state.junkBuckets = d.buckets || [];
          state.junkLoaded = true;
          renderJunk();
          break;

        case 'junk_cleaned':
          state.junkBuckets = d.buckets || state.junkBuckets;
          renderJunk();
          toast(`Cleaned ${d.count || 0} items (${formatBytes(d.freedBytes || 0)} freed)`);
          break;

        case 'trash_complete':
          if (d.drives) {
            state.drives = d.drives;
            renderDrives();
          }
          clearSelection();
          toast(`Moved ${d.moved || 0} items (${formatBytes(d.freedBytes || 0)}) to Recycle Bin`);
          if (state.activePath) startScan(state.activePath);
          break;
      }
    });
  }

  // === AUTOMATED SNAPSHOT HOOKS ===
  window.__spacyScanDone = false;
  window.__spacyDupDone = false;
  window.__spacyTestSeed = (path) => {
    window.__spacyScanDone = false;
    window.__spacyDupDone = false;
    post('scan_junk');
    if (path) startScan(path);
  };
  window.__spacyRunDuplicates = (path) => {
    window.__spacyDupDone = false;
    if (path) post('scan_duplicates', { path });
  };
  window.__spacySwitchView = (viewName) => switchView(viewName);
  window.__spacySetTheme = (mode) => applyTheme(mode);

  bindUI();
  bindHostEvents();
  refreshIcons();
  requestAnimationFrame(moveNavIndicator);
  post('init');
})();
