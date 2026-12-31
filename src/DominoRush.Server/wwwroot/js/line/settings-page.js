// Full-screen line settings: sound, the tutorial replay and a short controls reminder.
import { lineEl as el } from './line-page.js';

export function createSettingsPage({ page, host }) {
  function open() {
    page.open({ heading: 'Settings', className: 'settings-screen' });
    const body = page.getBody();
    const wrap = el('div', 'line-settings');

    const soundCard = el('section', 'line-setting-card');
    soundCard.setAttribute('aria-label', 'Sound');
    const soundRow = el('label', 'line-setting-toggle');
    const soundText = el('span', 'line-setting-text');
    soundText.append(el('strong', null, 'Sound effects'), el('small', null, 'Strike, combo, shield and raid sounds.'));
    const checkbox = document.createElement('input');
    checkbox.type = 'checkbox';
    checkbox.className = 'line-toggle-input';
    checkbox.checked = host.getSound();
    checkbox.addEventListener('change', () => {
      host.setSound(checkbox.checked);
      if (checkbox.checked) host.tone(660, 0.1, 'sine', 0.035);
    });
    const switchBox = el('span', 'line-toggle');
    switchBox.append(checkbox, el('span', 'line-toggle-track'));
    soundRow.append(soundText, switchBox);
    soundCard.append(soundRow);
    wrap.append(soundCard);

    const tutorialCard = el('section', 'line-setting-card');
    tutorialCard.setAttribute('aria-label', 'Tutorial');
    const tutorialText = el('div', 'line-setting-text');
    tutorialText.append(el('strong', null, 'How to play'), el('small', null, 'Meet Rocco and see the four basics of the line again.'));
    const tutorialButton = el('button', 'line-action', 'Replay tutorial');
    tutorialButton.type = 'button';
    tutorialButton.addEventListener('click', () => {
      page.close();
      host.replayTutorial();
    });
    const tutorialRow = el('div', 'line-setting-row');
    tutorialRow.append(tutorialText, tutorialButton);
    tutorialCard.append(tutorialRow);
    wrap.append(tutorialCard);

    const controlsCard = el('section', 'line-setting-card');
    controlsCard.setAttribute('aria-label', 'Controls');
    controlsCard.append(
      el('h3', 'line-setting-heading', 'Controls'),
      el('ul', 'line-setting-list', [
        el('li', null, 'Tap STRIKE to reveal the next stone. Hold STRIKE to turn AUTO on or off.'),
        el('li', null, 'Tap the xN chip to change the bet: xN spends N turns for ONE stone and multiplies that stone\'s Coins and Gems by N.'),
        el('li', null, 'Fire arms a guaranteed match on the next stone; Echo, Bomb, Chain and Key boost the run.'),
        el('li', null, 'Each run starts with 3 Rocco saves: your first 3 mismatches are caught and the run continues.'),
        el('li', null, 'Raid tokens: reveal 10 stones in one knock or build a 5-stone line. An ATTACK tile arms the raid.'),
        el('li', null, 'Raid: tap RAID, pick a rival and a floor, then tap STRIKE when the comet crosses the golden ring.'),
        el('li', null, 'Every panel button on the main screen opens its own full page.'),
      ]),
    );
    wrap.append(controlsCard);

    body.replaceChildren(wrap);
  }

  return { open };
}
