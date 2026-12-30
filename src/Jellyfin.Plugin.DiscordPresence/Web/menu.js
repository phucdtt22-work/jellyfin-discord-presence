// Adds "Discord Presence" below "Profile" in Jellyfin's user menu and on its settings page.
(() => {
  'use strict';
  const url = new URL('../DiscordPresence', document.currentScript.src).href;
  const label = 'Discord Presence';
  const icon = 'M4 3h16a2 2 0 0 1 2 2v11a2 2 0 0 1-2 2h-9l-5 4v-4H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2zm6 4v7l6-3.5z';

  // Copies Jellyfin's own "Profile" entry, so the new one follows the theme.
  function add(profile, className) {
    const link = profile.cloneNode(true);
    link.classList.remove('Mui-focusVisible', 'Mui-selected', 'lnkUserProfile');
    link.classList.add(className);
    link.removeAttribute('id');
    link.removeAttribute('autofocus');
    link.href = url;
    // A new tab, because leaving the page would stop playback.
    link.target = '_blank';
    link.rel = 'noopener';
    profile.after(link);
    return link;
  }

  function addToMenu() {
    const profile = document.querySelector('#app-user-menu a[href*="/userprofile"]');
    if (!profile || document.querySelector('.dpMenuLink')) return;
    const text = profile.querySelector('.MuiListItemText-primary') || profile.querySelector('.MuiListItemText-root');
    const path = profile.querySelector('svg path');
    if (!text || !path) return;
    const link = add(profile, 'dpMenuLink');
    link.tabIndex = -1;
    link.querySelector('.' + text.classList[text.classList.length - 1]).textContent = label;
    link.querySelector('svg').replaceChildren(path.cloneNode());
    link.querySelector('svg path').setAttribute('d', icon);
    link.addEventListener('click', () => {
      const backdrop = document.querySelector('#app-user-menu > .MuiBackdrop-root');
      if (backdrop) backdrop.click();
    });
  }

  function addToSettings() {
    if (document.documentElement.classList.contains('layout-tv')) return;
    for (const profile of document.querySelectorAll('a.lnkUserProfile')) {
      if (profile.parentElement.querySelector('.dpSettingsLink')) continue;
      // Administrators can open this page for someone else, but the link always opens your own settings.
      const user = /[?&]userId=([^&]+)/.exec(profile.getAttribute('href') || '');
      if (user && window.ApiClient && user[1] !== window.ApiClient.getCurrentUserId()) continue;
      const text = profile.querySelector('.listItemBodyText');
      const symbol = profile.querySelector('.listItemIcon');
      if (!text || !symbol) continue;
      const link = add(profile, 'dpSettingsLink');
      link.querySelector('.listItemBodyText').textContent = label;
      link.querySelector('.listItemIcon').classList.replace('person', 'forum');
    }
  }

  let queued = false;
  function update() {
    queued = false;
    addToMenu();
    addToSettings();
  }

  new MutationObserver(() => {
    if (queued) return;
    queued = true;
    requestAnimationFrame(update);
  }).observe(document.body, { childList: true, subtree: true });
  update();
})();
