// Create context menu items
browser.contextMenus.create({
  id: "pick-images",
  title: "🏞️  Image Picker (ESC to stop)",
  contexts: ["all"]
});

browser.contextMenus.create({
  id: "download-video",
  title: "▶️  Video Download",
  contexts: ["all"]
});

// Function to detect video embeds (Vimeo and YouTube) on a page
function detectVideoEmbeds() {
  
  const allVideos = [];
  const processedIds = new Set();
  
  // Helper to find title from iframe's parent container
  function findVideoTitle(iframe) {
    let parent = iframe;
    let attempts = 0;
    
    // Search parent containers for title text
    while (parent && attempts < 6) {
      parent = parent.parentElement;
      attempts++;
      
      if (parent) {
        // Look for headings in container
        const headings = parent.querySelectorAll('h1, h2, h3, h4, h5, h6');
        for (const heading of headings) {
          const text = heading.textContent.trim();
          if (text && text.length > 3 && text.length < 100) {
            return text;
          }
        }
        
        // Look for titles in data attributes or aria-labels
        const ariaLabel = parent.getAttribute('aria-label');
        if (ariaLabel && ariaLabel.length > 3) return ariaLabel;
        
        const title = parent.getAttribute('title');
        if (title && title.length > 3) return title;
        
        // Look for figcaption or similar descriptive elements
        const figcaption = parent.querySelector('figcaption');
        if (figcaption) {
          const text = figcaption.textContent.trim();
          if (text && text.length > 3) return text;
        }
        
        // Look for any nearby text elements
        const textElements = parent.querySelectorAll('p, span, div[class*="title"], div[class*="caption"]');
        for (const element of textElements) {
          const text = element.textContent.trim();
          if (text && text.length > 5 && text.length < 80 && !text.includes('http')) {
            return text;
          }
        }
      }
    }
    
    return null;
  }
  
  // Find all Vimeo iframes
  const vimeoIframes = document.querySelectorAll('iframe[src*="player.vimeo.com/video/"]');
  
  vimeoIframes.forEach((iframe, index) => {
    try {
      const src = iframe.src;
      
      // Extract Vimeo ID using regex
      const match = src.match(/player\.vimeo\.com\/video\/(\d+)/);
      if (match) {
        const vimeoId = match[1];
        
        // Avoid duplicates
        if (processedIds.has('vimeo_' + vimeoId)) {
          return;
        }
        processedIds.add('vimeo_' + vimeoId);
        
        // Try to find a meaningful title
        let title = findVideoTitle(iframe);
        if (!title) {
          title = 'Vimeo Video ' + vimeoId;
        }
        
        // Use original embed URL to preserve ?h= hash for private videos
        const vimeoUrl = iframe.src.split('#')[0];
        
        
        allVideos.push({
          id: vimeoId,
          url: vimeoUrl,
          title: title,
          platform: 'vimeo',
          originalSrc: src
        });
      }
    } catch (error) {
      console.error('Error processing Vimeo iframe:', error);
    }
  });
  
  // Find all YouTube iframes
  const youtubeIframes = document.querySelectorAll('iframe[src*="youtube.com/embed/"], iframe[src*="youtube-nocookie.com/embed/"]');
  
  youtubeIframes.forEach((iframe, index) => {
    try {
      const src = iframe.src;
      
      // Extract YouTube ID using regex
      const match = src.match(/\/embed\/([a-zA-Z0-9_-]+)/);
      if (match) {
        const youtubeId = match[1];
        
        // Avoid duplicates
        if (processedIds.has('youtube_' + youtubeId)) {
          return;
        }
        processedIds.add('youtube_' + youtubeId);
        
        // Try to find a meaningful title
        let title = findVideoTitle(iframe);
        if (!title) {
          title = 'YouTube Video ' + youtubeId;
        }
        
        // Construct YouTube URL
        const youtubeUrl = 'https://www.youtube.com/watch?v=' + youtubeId;
        
        
        allVideos.push({
          id: youtubeId,
          url: youtubeUrl,
          title: title,
          platform: 'youtube',
          originalSrc: src
        });
      }
    } catch (error) {
      console.error('Error processing YouTube iframe:', error);
    }
  });
  
  // Find Mux videos from <mux-player> elements, thumbnails, and page data
  const muxIds = new Set();

  // Check <mux-player> web components for playback-id attribute
  document.querySelectorAll('mux-player[playback-id]').forEach(function(player) {
    var playbackId = player.getAttribute('playback-id');
    if (playbackId) muxIds.add(playbackId);
  });

  // Also extract playback IDs from mux-player poster attributes (fallback if playback-id not set yet)
  document.querySelectorAll('mux-player[poster*="image.mux.com"]').forEach(function(player) {
    var match = player.getAttribute('poster').match(/image\.mux\.com\/([A-Za-z0-9]+)/);
    if (match) muxIds.add(match[1]);
  });

  // Check img elements for Mux thumbnail URLs
  document.querySelectorAll('img[src*="image.mux.com"]').forEach(function(img) {
    var match = img.src.match(/image\.mux\.com\/([A-Za-z0-9]+)/);
    if (match) muxIds.add(match[1]);
  });

  // Check __NEXT_DATA__ for playbackId fields
  var nextDataScript = document.querySelector('script#__NEXT_DATA__');
  if (nextDataScript) {
    try {
      var nextText = nextDataScript.textContent;
      var re = /"playbackId"\s*:\s*"([A-Za-z0-9]+)"/g;
      var m;
      while ((m = re.exec(nextText)) !== null) {
        muxIds.add(m[1]);
      }
    } catch (e) {}
  }

  // Also check other inline scripts
  document.querySelectorAll('script:not([src])').forEach(function(script) {
    var text = script.textContent;
    if (text.indexOf('playbackId') !== -1 || text.indexOf('mux.com') !== -1) {
      var re = /"playbackId"\s*:\s*"([A-Za-z0-9]+)"/g;
      var m;
      while ((m = re.exec(text)) !== null) {
        muxIds.add(m[1]);
      }
    }
  });


  // Build a clean base title from page title (strip site name suffixes)
  var pageTitle = document.title || '';
  // Remove common site name patterns: " — Site Name", " | Site Name", " - Site Name"
  var cleanPageTitle = pageTitle.replace(/\s*[\|\u2014\u2013\-]\s*[^|\u2014\u2013\-]*$/, '').trim();
  if (!cleanPageTitle) cleanPageTitle = 'Video';

  var muxIndex = 0;
  var muxTotal = muxIds.size;

  muxIds.forEach(function(playbackId) {
    if (processedIds.has('mux_' + playbackId)) return;
    processedIds.add('mux_' + playbackId);
    muxIndex++;

    var downloadUrl = 'https://stream.mux.com/' + playbackId + '/high.mp4';

    // Try to find title from nearby mux-player or thumbnail element
    var title = null;
    var muxPlayer = document.querySelector('mux-player[playback-id="' + playbackId + '"]');
    if (muxPlayer) title = findVideoTitle(muxPlayer);
    if (!title) {
      var thumbImg = document.querySelector('img[src*="' + playbackId + '"]');
      if (thumbImg) title = findVideoTitle(thumbImg);
    }

    // Fall back to page title with sequence number
    if (!title) {
      title = muxTotal > 1 ? cleanPageTitle + ' - Video ' + muxIndex : cleanPageTitle;
    }

    allVideos.push({
      id: playbackId,
      url: downloadUrl,
      title: title,
      platform: 'mux',
      originalSrc: 'https://stream.mux.com/' + playbackId
    });
  });

  return allVideos;
}

// Combined video download:
// 1. Run detectVideoEmbeds() to find Vimeo/YouTube/Mux iframes
// 2. If any found, send to /download as triggerVideoDownload would
// 3. If none found, classify the URL
// 4. If supported by yt-dlp, send to /download as type 'video'
// 5. If not supported, fall back to DOM scan
// Collapse a scraped video list by normalized URL, keeping first-seen order —
// earlier scan passes carry better titles and thumbnails than the later regex ones.
// Mirrors core/media_list.py on the app side.
function dedupeVideos(videos) {
  if (!videos || !videos.length) return [];
  const seen = new Set();
  const unique = [];
  for (const video of videos) {
    if (!video || !video.url) continue;
    let key = video.url.trim();
    try {
      const u = new URL(key);
      u.hash = '';
      key = u.href;
    } catch (e) {
      // blob:/data:/relative — compare the raw string
    }
    if (seen.has(key)) continue;
    seen.add(key);
    unique.push(video);
  }
  return unique;
}

// Tabs with a page scan in flight. Guards against a second context-menu click
// or shortcut press launching a parallel scan and doubling the video list.
const scanningTabs = new Set();

// Show/update/remove the in-page "Scanning…" pill and toasts (see page-ui.js).
// The scan runs in the page, so the feedback has to live there too — the app
// doesn't know a scan started.
function showPageUI(tabId, command) {
  if (!tabId) return;
  browser.tabs.executeScript(tabId, {
    code: `(${dlwithitPageUI.toString()})(${JSON.stringify(command)});`
  }).catch(() => {});  // Cosmetic — a page that blocks injection shouldn't break the scan.
}

function setScanBanner(tabId, text) {
  showPageUI(tabId, { banner: text });
}

// afterWake: this run follows a wake, so don't wake again if the app still can't be reached.
function triggerCombinedVideoDownload(tab, afterWake = false) {
  if (scanningTabs.has(tab.id)) {
    showPageUI(tab.id, { toast: DLWITHIT_TOASTS.stillScanning });
    return;
  }
  scanningTabs.add(tab.id);

  browser.tabs.executeScript(tab.id, {
    code: `
      (function() {
        ${detectVideoEmbeds.toString()}

        const videoEmbeds = detectVideoEmbeds();

        let thumbnail = null;
        const metaTags = [
          'meta[property="og:image"]',
          'meta[name="twitter:image"]',
          'meta[itemprop="thumbnailUrl"]',
          'link[rel="image_src"]'
        ];
        for (const selector of metaTags) {
          const meta = document.querySelector(selector);
          if (meta) {
            thumbnail = meta.content || meta.href;
            break;
          }
        }
        if (window.location.hostname.includes('youtube.com')) {
          const videoId = new URLSearchParams(window.location.search).get('v');
          if (videoId) {
            thumbnail = 'https://img.youtube.com/vi/' + videoId + '/maxresdefault.jpg';
          }
        }
        if (window.location.hostname.includes('instagram.com')) {
          const img = document.querySelector('article img');
          if (img) thumbnail = img.src;
        }

        return {
          embeds: videoEmbeds,
          pageData: {
            title: document.title,
            thumbnail: thumbnail,
            source: window.location.hostname,
            url: window.location.href
          }
        };
      })();
    `
  }, function(results) {
    if (browser.runtime.lastError) {
      scanningTabs.delete(tab.id);
      return;
    }

    const result = results && results[0] || { embeds: [], pageData: {} };
    const videoEmbeds = result.embeds;
    const pageData = result.pageData;
    const pageUrl = pageData.url || tab.url;

    if (videoEmbeds.length >= 1) {
      // Platform embeds found — replicate triggerVideoDownload behaviour exactly
      scanningTabs.delete(tab.id);
      if (videoEmbeds.length >= 2) {
        const detectedVideos = videoEmbeds.map(video => ({
          id: video.id,
          platform: video.platform,
          url: video.url,
          title: video.title
        }));
        sendToNativeApp({
          type: 'video',
          url: pageUrl,
          title: pageData.title || tab.title,
          thumbnail: pageData.thumbnail,
          pageUrl: pageUrl,
          source: pageData.source || new URL(pageUrl).hostname,
          detectedMultipleEmbeds: true,
          embedCount: videoEmbeds.length,
          embedPlatforms: videoEmbeds.map(v => v.platform),
          detectedVideos: detectedVideos
        }, tab.id);
      } else {
        // Single embed — send page URL to yt-dlp as triggerVideoDownload does
        sendToNativeApp({
          type: 'video',
          url: pageUrl,
          title: pageData.title || tab.title,
          thumbnail: pageData.thumbnail,
          pageUrl: pageUrl,
          source: pageData.source || new URL(pageUrl).hostname
        }, tab.id);
      }
    } else {
      // No platform embeds — classify the URL
      fetch('http://127.0.0.1:5555/classify', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ url: pageUrl })
      })
      .then(response => response.json())
      .then(classified => {
        if (classified.supported) {
          scanningTabs.delete(tab.id);
          sendToNativeApp({
            type: 'video',
            url: pageUrl,
            title: pageData.title || tab.title,
            thumbnail: pageData.thumbnail,
            pageUrl: pageUrl,
            source: pageData.source || new URL(pageUrl).hostname
          }, tab.id);
        } else {
          setScanBanner(tab.id, 'Scanning page for videos…');
          // Apple product-page animations first; the scan below picks them up.
          browser.tabs.executeScript(tab.id, { file: 'apple-media.js' }, function() {
          if (browser.runtime.lastError) { /* the scan still runs without it */ }
          browser.tabs.executeScript(tab.id, {
            code: `
              (function() {
                ${dlwithitPageUI.toString()}
                ${dlwithitNoVideosToast.toString()}

                function sendVideosToBackground(videos, pageTitle, pageUrl) {
                  browser.runtime.sendMessage({
                    action: 'videos-found',
                    videos: videos,
                    pageTitle: pageTitle,
                    pageUrl: pageUrl
                  });
                }

                try {
                  const videos = [];
                  const processedUrls = new Set();

                  // 0. Apple product-page animations (apple-media.js, injected just before this scan)
                  const apple = window.__dlwithitScanAppleMedia ? window.__dlwithitScanAppleMedia() : { videos: [], folders: [] };
                  apple.videos.forEach(video => { processedUrls.add(video.url); videos.push(video); });

                  function resolveUrl(url) {
                    if (!url) return null;
                    // Themes ship a tiny base64 placeholder as a <video src> to
                    // prime the player. It isn't media anyone wants, and the app
                    // downloads over HTTP so it can't fetch a data: URI anyway.
                    if (/^data:/i.test(url.trim())) return null;
                    try {
                      return new URL(url, window.location.href).href;
                    } catch {
                      return null;
                    }
                  }

                  function findNearbyText(element) {
                    let parent = element;
                    let attempts = 0;
                    while (parent && attempts < 5) {
                      parent = parent.parentElement;
                      attempts++;
                      const headings = parent ? parent.querySelectorAll('h1, h2, h3, h4, h5') : [];
                      for (const heading of headings) {
                        const text = heading.textContent.trim();
                        if (text && text.length > 3 && text.length < 100) return text;
                      }
                      if (parent) {
                        const ariaLabel = parent.getAttribute('aria-label');
                        if (ariaLabel && ariaLabel.length > 3) return ariaLabel;
                        const title = parent.getAttribute('title');
                        if (title && title.length > 3) return title;
                      }
                    }
                    return null;
                  }

                  function findNearbyImage(element) {
                    if (element && element.poster) return resolveUrl(element.poster);
                    let parent = element;
                    let attempts = 0;
                    while (parent && attempts < 4) {
                      parent = parent.parentElement;
                      attempts++;
                      if (parent) {
                        const imgs = parent.querySelectorAll('img');
                        for (const img of imgs) {
                          if (img.src && !img.src.includes('data:') && img.width > 50) return resolveUrl(img.src);
                        }
                        const bgImage = window.getComputedStyle(parent).backgroundImage;
                        if (bgImage && bgImage !== 'none') {
                          const match = bgImage.match(/url\\(["']?(.+?)["']?\\)/);
                          if (match && !match[1].includes('data:')) return resolveUrl(match[1]);
                        }
                      }
                    }
                    const allImages = document.querySelectorAll('img');
                    for (const img of allImages) {
                      if (img.src && !img.src.includes('data:') && img.width > 200 && img.height > 100) return resolveUrl(img.src);
                    }
                    return null;
                  }

                  function getFilenameFromUrl(url) {
                    try {
                      const pathname = new URL(url).pathname;
                      const filename = pathname.split('/').pop();
                      if (filename && filename.includes('.')) return filename.split('.')[0];
                    } catch {}
                    return null;
                  }

                  // 1. <video> elements
                  const videoElements = document.querySelectorAll('video');
                  let blobVideoCount = 0;
                  videoElements.forEach((video, index) => {
                    if (video.src) {
                      if (video.src.startsWith('blob:')) { blobVideoCount++; return; }
                      const url = resolveUrl(video.src);
                      if (url && !processedUrls.has(url)) {
                        processedUrls.add(url);
                        let title = findNearbyText(video);
                        if (!title) { const fn = getFilenameFromUrl(url); title = fn || ('Video ' + (videos.length + 1)); }
                        videos.push({ url, type: 'direct', title, thumbnail: findNearbyImage(video), originalFilename: getFilenameFromUrl(url) });
                      }
                    }
                    video.querySelectorAll('source').forEach(source => {
                      if (source.src && source.src.startsWith('blob:')) { blobVideoCount++; return; }
                      const url = resolveUrl(source.src);
                      if (url && !processedUrls.has(url)) {
                        processedUrls.add(url);
                        let title = findNearbyText(video);
                        if (!title) { const fn = getFilenameFromUrl(url); title = fn || ('Video ' + (videos.length + 1)); }
                        videos.push({ url, type: source.type || 'direct', title, thumbnail: findNearbyImage(video), originalFilename: getFilenameFromUrl(url) });
                      }
                    });
                  });

                  // 2. data attribute videos
                  document.querySelectorAll('[data-video-src], [data-mp4-src], video[data-src]').forEach(element => {
                    ['data-video-src', 'data-mp4-src', 'data-src'].forEach(attr => {
                      const url = element.getAttribute(attr);
                      if (url) {
                        const fullUrl = resolveUrl(url);
                        if (fullUrl && !processedUrls.has(fullUrl)) {
                          processedUrls.add(fullUrl);
                          let title = findNearbyText(element);
                          if (!title) { const fn = getFilenameFromUrl(fullUrl); title = fn || ('Video ' + (videos.length + 1)); }
                          videos.push({ url: fullUrl, type: 'data-attribute', title, thumbnail: findNearbyImage(element), originalFilename: getFilenameFromUrl(fullUrl) });
                        }
                      }
                    });
                  });

                  // 3. srcset attributes
                  document.querySelectorAll('[srcset*=".mp4"]').forEach(element => {
                    const srcset = element.getAttribute('srcset');
                    if (srcset) {
                      const matches = srcset.match(/[^\\s,]+\\.mp4/g);
                      if (matches) {
                        matches.forEach(match => {
                          const url = resolveUrl(match);
                          if (url && !processedUrls.has(url)) {
                            processedUrls.add(url);
                            let title = findNearbyText(element);
                            if (!title) { const fn = getFilenameFromUrl(url); title = fn || ('Video ' + (videos.length + 1)); }
                            videos.push({ url, type: 'srcset', title, thumbnail: findNearbyImage(element), originalFilename: getFilenameFromUrl(url) });
                          }
                        });
                      }
                    }
                  });

                  // 4. Squarespace (data-config-video)
                  document.querySelectorAll('[data-config-video]').forEach(element => {
                    try {
                      const configJson = element.getAttribute('data-config-video');
                      if (!configJson) return;
                      const config = JSON.parse(configJson);
                      const sc = config.structuredContent || {};
                      const alexandriaUrl = sc.alexandriaUrl || config.alexandriaUrl;
                      const systemDataId = config.systemDataId;
                      if (alexandriaUrl && systemDataId) {
                        const baseUrl = alexandriaUrl.replace(/\\{variant\\}$/, '').replace(/\\/$/, '');
                        const hlsUrl = baseUrl + '/playlist.m3u8';
                        if (!processedUrls.has(hlsUrl)) {
                          processedUrls.add(hlsUrl);
                          const title = config.filename ? config.filename.replace(/\\.[^.]+$/, '') : findNearbyText(element) || ('Video ' + (videos.length + 1));
                          videos.push({ url: hlsUrl, type: 'hls', title, thumbnail: findNearbyImage(element), originalFilename: config.filename || null });
                        }
                      }
                    } catch (e) {}
                  });

                  // 5. All data-* attributes
                  document.querySelectorAll('*').forEach(element => {
                    for (const attr of element.attributes) {
                      if (!attr.name.startsWith('data-') || attr.name === 'data-config-video') continue;
                      const val = attr.value;
                      if (!val || val.length > 2000) continue;
                      const urlMatches = val.match(/https?:\\/\\/[^\\s"'<>]+\\.(mp4|webm|mov|m3u8)(\\?[^\\s"'<>]*)?/gi);
                      if (urlMatches) {
                        urlMatches.forEach(url => {
                          if (!processedUrls.has(url)) {
                            processedUrls.add(url);
                            const isHls = url.toLowerCase().includes('.m3u8');
                            let title = findNearbyText(element);
                            if (!title) { const fn = getFilenameFromUrl(url); title = fn || ('Video ' + (videos.length + 1)); }
                            videos.push({ url, type: isHls ? 'hls' : 'data-attribute', title, thumbnail: findNearbyImage(element), originalFilename: getFilenameFromUrl(url) });
                          }
                        });
                      }
                    }
                  });

                  // 6. Inline <script> tags
                  document.querySelectorAll('script:not([src])').forEach(script => {
                    const text = script.textContent;
                    if (!text || text.length > 500000) return;
                    const urlPattern = /https?:\\/\\/[^\\s"'<>{}]+\\.(mp4|webm|mov)(\\?[^\\s"'<>{}]*)?/gi;
                    let match;
                    while ((match = urlPattern.exec(text)) !== null) {
                      const url = match[0];
                      if (!processedUrls.has(url)) {
                        processedUrls.add(url);
                        videos.push({ url, type: 'script-json', title: getFilenameFromUrl(url) || ('Video ' + (videos.length + 1)), thumbnail: null, originalFilename: getFilenameFromUrl(url) });
                      }
                    }
                  });

                  // 7. Preload/prefetch link tags
                  document.querySelectorAll('link[rel="preload"][as="video"], link[rel="prefetch"][as="video"], link[rel="preload"][href*=".mp4"], link[rel="preload"][href*=".webm"], link[rel="prefetch"][href*=".mp4"]').forEach(link => {
                    const url = resolveUrl(link.href);
                    if (url && !processedUrls.has(url)) {
                      processedUrls.add(url);
                      videos.push({ url, type: 'preload', title: getFilenameFromUrl(url) || ('Video ' + (videos.length + 1)), thumbnail: null, originalFilename: getFilenameFromUrl(url) });
                    }
                  });

                  // 8. Meta tags
                  ['meta[property="og:video"]', 'meta[property="og:video:url"]', 'meta[property="og:video:secure_url"]', 'meta[name="twitter:player:stream"]'].forEach(selector => {
                    const meta = document.querySelector(selector);
                    if (meta && meta.content) {
                      const url = resolveUrl(meta.content);
                      if (url && !processedUrls.has(url)) {
                        processedUrls.add(url);
                        const isHls = url.toLowerCase().includes('.m3u8');
                        videos.push({ url, type: isHls ? 'hls' : 'meta-tag', title: document.title || ('Video ' + (videos.length + 1)), thumbnail: null, originalFilename: getFilenameFromUrl(url) });
                      }
                    }
                  });

                  // 9. Mux detection
                  const muxIds = new Set();
                  document.querySelectorAll('mux-player[playback-id]').forEach(player => {
                    const playbackId = player.getAttribute('playback-id');
                    if (playbackId) muxIds.add(playbackId);
                  });
                  document.querySelectorAll('mux-player[poster*="image.mux.com"]').forEach(player => {
                    const match = player.getAttribute('poster').match(/image\\.mux\\.com\\/([A-Za-z0-9]+)/);
                    if (match) muxIds.add(match[1]);
                  });
                  document.querySelectorAll('img[src*="image.mux.com"]').forEach(img => {
                    const match = img.src.match(/image\\.mux\\.com\\/([A-Za-z0-9]+)/);
                    if (match) muxIds.add(match[1]);
                  });
                  document.querySelectorAll('[srcset*="image.mux.com"], [style*="image.mux.com"], [poster*="image.mux.com"]').forEach(el => {
                    const text = el.getAttribute('srcset') || el.getAttribute('style') || el.getAttribute('poster') || '';
                    const matches = text.matchAll(/image\\.mux\\.com\\/([A-Za-z0-9]+)/g);
                    for (const m of matches) muxIds.add(m[1]);
                  });

                  // 10. __NEXT_DATA__ and inline scripts for Mux playbackId
                  const nextDataScript = document.querySelector('script#__NEXT_DATA__');
                  if (nextDataScript) {
                    try {
                      const nextData = nextDataScript.textContent;
                      const playbackMatches = nextData.matchAll(/"playbackId"\\s*:\\s*"([A-Za-z0-9]+)"/g);
                      for (const m of playbackMatches) muxIds.add(m[1]);
                    } catch (e) {}
                  }
                  document.querySelectorAll('script:not([src])').forEach(script => {
                    const text = script.textContent;
                    if (text.includes('playbackId') || text.includes('mux.com')) {
                      const matches = text.matchAll(/"playbackId"\\s*:\\s*"([A-Za-z0-9]+)"/g);
                      for (const m of matches) muxIds.add(m[1]);
                    }
                  });

                  const rawPageTitle = document.title || '';
                  const cleanPageTitle = rawPageTitle.replace(/\\s*[|\\u2014\\u2013-]\\s*[^|\\u2014\\u2013-]*$/, '').trim() || 'Video';
                  let muxIndex = 0;
                  const muxTotal = muxIds.size;
                  muxIds.forEach(playbackId => {
                    const downloadUrl = 'https://stream.mux.com/' + playbackId + '/high.mp4';
                    const thumbnailUrl = 'https://image.mux.com/' + playbackId + '/thumbnail.jpg?time=0';
                    if (!processedUrls.has(downloadUrl)) {
                      processedUrls.add(downloadUrl);
                      muxIndex++;
                      let title = null;
                      const muxPlayer = document.querySelector('mux-player[playback-id="' + playbackId + '"]');
                      if (muxPlayer) title = findNearbyText(muxPlayer);
                      if (!title) {
                        const thumbImg = document.querySelector('img[src*="' + playbackId + '"]');
                        if (thumbImg) title = findNearbyText(thumbImg);
                      }
                      if (!title) title = muxTotal > 1 ? cleanPageTitle + ' - Video ' + muxIndex : cleanPageTitle;
                      videos.push({ url: downloadUrl, type: 'mux', title, thumbnail: thumbnailUrl, originalFilename: playbackId });
                    }
                  });

                  // A file playing out of an Apple animation folder is just one screen size of
                  // that animation's entry — the app picks the biggest.
                  for (let i = videos.length - 1; i >= 0; i--) {
                    if (videos[i].type !== 'apple-anim' && apple.folders.some(f => videos[i].url.startsWith(f))) videos.splice(i, 1);
                  }

                  if (videos.length === 0) {
                    // Drop the scanning banner before showing the message.
                    dlwithitPageUI({ banner: null, toast: dlwithitNoVideosToast(blobVideoCount) });
                  } else {
                    sendVideosToBackground(videos, document.title, window.location.href);
                  }
                } catch (error) {
                  console.error('Error scanning for videos:', error);
                  dlwithitPageUI({ banner: null, toast: { title: 'Couldn’t scan this page for videos', body: error.message, type: 'warning' } });
                }
              })();
            `
          }, function() {
            scanningTabs.delete(tab.id);
            setScanBanner(tab.id, null);
            if (browser.runtime.lastError) {
              console.error('Script injection error:', browser.runtime.lastError);
            }
          });
          });
        }
      })
      .catch(async () => {
        scanningTabs.delete(tab.id);
        setScanBanner(tab.id, null);
        if (afterWake) {
          showPageUI(tab.id, { toast: DLWITHIT_TOASTS.cantConnect });
          return;
        }
        showPageUI(tab.id, { toast: DLWITHIT_TOASTS.launching });
        const up = await wakeApp(tab.id);
        showPageUI(tab.id, { toast: null });
        // Once the app is up, run the scan again so one key press is enough.
        if (up) triggerCombinedVideoDownload(tab, true);
        else showPageUI(tab.id, { toast: DLWITHIT_TOASTS.cantConnect });
      });
    }
  });
}

// Handle keyboard shortcuts
browser.commands.onCommand.addListener((command) => {

  // Get the active tab for all commands
  browser.tabs.query({ active: true, currentWindow: true }, function(tabs) {
    if (!tabs || !tabs[0]) {
      return;
    }

    const tab = tabs[0];

    if (command === "pick-images") {
      // Same as context menu pick-images - inject image picker
      browser.tabs.executeScript(tab.id, { file: "image-picker.js" });
    }
    else if (command === "download-video") {
      triggerCombinedVideoDownload(tab);
    }
  });
});

// Handle context menu clicks
browser.contextMenus.onClicked.addListener((info, tab) => {

  if (info.menuItemId === "download-video") {
    triggerCombinedVideoDownload(tab);
  }

  else if (info.menuItemId === "pick-images") {
    // Inject the image picker script
    browser.tabs.executeScript(tab.id, { file: "image-picker.js" });
  }
});

// Listen for messages from content scripts
browser.runtime.onMessage.addListener((message, sender) => {
  
  if (message.action === "download-image") {
    sendToNativeApp({
      type: 'image',
      url: message.url,
      thumbnail: message.thumbnail || message.url,
      pageUrl: sender.tab.url,
      source: new URL(sender.tab.url).hostname
    }, sender.tab.id);
  }
  else if (message.action === "videos-found") {

    // Send to native app, deduped — the scan finds the same file through
    // several selectors (<video src>, its <source>, data-*, inline script).
    sendToNativeApp({
      type: 'video-list',
      videos: dedupeVideos(message.videos),
      pageTitle: message.pageTitle,
      pageUrl: message.pageUrl,
      source: new URL(message.pageUrl).hostname
    }, sender.tab.id);
  }
});

// Polls the engine's /health until it answers or ~12 s pass. A cold start
// (first launch, slower PCs) can take longer than a fixed wait.
async function waitForEngine(timeoutMs = 12000) {
  const end = Date.now() + timeoutMs;
  while (Date.now() < end) {
    try {
      const r = await fetch('http://127.0.0.1:5555/health');
      if (r.ok) return true;
    } catch {}
    await new Promise(r => setTimeout(r, 400));
  }
  return false;
}

// Opens dlwithit through its dlwithit:// link and waits up to 30 s for it to answer.
// The link opens in a tab in front that stays open until the app answers: the
// browser's first-time "open dlwithit?" prompt lives in that tab, and a hidden tab
// closed after 1.5 s never showed it (found on Windows). Then the page's tab
// comes back to the front. Returns true if the app answered.
async function wakeApp(returnTabId) {
  let t = null;
  try { t = await browser.tabs.create({ url: 'dlwithit://wake', active: true }); } catch {}
  const up = await waitForEngine(30000);
  if (t) {
    browser.tabs.remove(t.id).catch(() => {});
    if (returnTabId != null) browser.tabs.update(returnTabId, { active: true }).catch(() => {});
  }
  return up;
}

// Send data to native app. tabId, when given, is where the "couldn't connect"
// message shows — alert() doesn't work from a background page.
async function sendToNativeApp(data, tabId) {
  const post = () => fetch('http://127.0.0.1:5555/download', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(data)
  }).then(r => r.json());

  try {
    await post();
  } catch {
    showPageUI(tabId, { toast: DLWITHIT_TOASTS.launching });
    await wakeApp(tabId);
    showPageUI(tabId, { toast: null });
    try {
      await post();
    } catch {
      showPageUI(tabId, { toast: DLWITHIT_TOASTS.cantConnect });
    }
  }
}
