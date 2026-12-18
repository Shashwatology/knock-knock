import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import {runInNewContext} from 'node:vm';

// Exercise the page's real event handlers against a small DOM stub.
const html = readFileSync(new URL('../index.html', import.meta.url), 'utf8');
const elements = new Map([...html.matchAll(/ id="([^"]+)"/g)].map(([, id]) =>
  [id, {children: [], prepend(){}, replaceChildren(){}}]));
const get = id => elements.get(id);
const click = id => {assert.ok(!get(id).disabled); get(id).onclick()};
get('duration').value = '24';
runInNewContext(html.split('<script>')[1].split('</script>')[0], {
  document: {getElementById:get, createElement:()=>({append(){}})}
});
click('connect');
click('power');
click('advance');
click('power');
click('connect');
assert.equal(get('session').textContent, 'Viewing home laptop');
assert.match(get('expiry').textContent, /22h left/);
click('end');
assert.equal(get('session').textContent, 'Disconnected');
click('connect');
assert.match(get('result').textContent, /Denied.*expired/);
get('duration').value = '48';
get('duration').onchange();
assert.match(get('expiry').textContent, /48h left/);
click('power');
click('revoke');
click('power');
click('connect');
assert.match(get('result').textContent, /Denied.*revoked/);
console.log('Playground events passed');
