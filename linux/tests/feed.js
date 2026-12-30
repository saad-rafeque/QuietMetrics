// Reads GitHub's real release feed: gjs -m linux/tests/feed.js <saved releases.atom>
import GLib from 'gi://GLib';
import System from 'system';
import {updatesFromFeed} from '../quietmetrics@saad-rafeque.github.io/lib/release.js';

const feed = new TextDecoder().decode(GLib.file_get_contents(ARGV[0])[1]);
print(feed.slice(feed.indexOf('<entry>'), feed.indexOf('<content')));
const beta = updatesFromFeed(feed, '0.0.1-beta.1').map(update => update.name);
const stable = updatesFromFeed(feed, '0.0.1').map(update => update.name);
print(`For a beta copy: ${beta.join(', ')}. For a stable copy: ${stable.join(', ')}.`);
if (!beta.length || !stable.length || stable.some(name => name.includes('beta'))) {
    print('FAIL: the live release feed was not understood');
    System.exit(1);
}
print('PASS: live release feed');
