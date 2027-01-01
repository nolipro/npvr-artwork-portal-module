'use strict';

(() => {
  if (!/\/guide\.html$/i.test(location.pathname)) return;

  const BADGE_CLASS = 'ap-guide-badges';

  const nativeIndicators = [
    'season-premiere',
    'season-finale',
    'series-premiere',
    'series-finale',
    'airing-live',
    'new-show'
  ];

  function getListing(element) {
    const match = /^listing-(\d+)$/.exec(element.id);

    if (!match) return null;

    const lookup = window.listingLookup;

    if (!lookup) return null;

    return lookup[Number(match[1])] || null;
  }

  function hasNativeIndicator(element) {
    return nativeIndicators.some(name =>
      element.classList.contains(name)
    );
  }

  function createBadge(text, type) {
    const badge = document.createElement('span');

    badge.className = `ap-guide-badge ap-guide-badge-${type}`;
    badge.textContent = text;

    return badge;
  }

  function updateListing(element) {
    if (element.querySelector(`.${BADGE_CLASS}`)) return;

    const listing = getListing(element);

    if (!listing) return;

    const width = element.getBoundingClientRect().width;

    if (width < 100) return;

    const badges = [];

    // Preserve NextPVR's native LIVE indicator.
    // Use the XMLTV Live genre only when the native indicator is absent.
    if (
      Array.isArray(listing.genres) &&
      listing.genres.includes('Live') &&
      listing.significance !== 'Live' &&
      !element.classList.contains('airing-live')
    ) {
      badges.push(createBadge('LIVE', 'live'));
    }

    if (
      Number.isInteger(listing.season) &&
      Number.isInteger(listing.episode) &&
      listing.season > 0 &&
      listing.episode > 0 &&
      width >= 160
    ) {
      badges.push(
        createBadge(
          `S${listing.season}E${listing.episode}`,
          'episode'
        )
      );
    }

    if (!badges.length) return;

    const container = document.createElement('span');
    container.className = BADGE_CLASS;

    badges.forEach(badge => container.appendChild(badge));

    element.appendChild(container);
  }

  let scheduled = false;

  function updateGuide() {
    document.querySelectorAll('.guide-listing')
      .forEach(updateListing);
  }

  function scheduleUpdate() {
    if (scheduled) return;

    scheduled = true;

    requestAnimationFrame(() => {
      scheduled = false;
      updateGuide();
    });
  }

  function start() {
    updateGuide();

    const observer = new MutationObserver(scheduleUpdate);

    observer.observe(document.body, {
      childList: true,
      subtree: true
    });

    window.addEventListener('resize', scheduleUpdate);
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', start, {
      once: true
    });
  } else {
    start();
  }
})();
