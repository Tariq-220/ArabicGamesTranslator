// Source frames keep their resolution while the visible player is compact.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const code = fs.readFileSync('android/phone/src/main/assets/xbox-frame.js', 'utf8');
let rect = {width: 240, height: 64};
let draw;
const video = {srcObject: {getVideoTracks: () => [{readyState: 'live'}]}, readyState: 2, paused: false, videoWidth: 1280, videoHeight: 720, currentTime: 1, getBoundingClientRect: () => rect};
const canvas = {width: 0, height: 0, getContext: () => ({drawImage: (...args) => {draw = args;}}), toDataURL: () => 'data:image/jpeg;base64,AA=='};
const context = {location: {hostname: 'www.xbox.com'}, document: {querySelectorAll: () => [video], createElement: () => canvas}, window: {__arabicBounds: [.10, .62, .80, .35]}};
function run() { return JSON.parse(vm.runInNewContext(code, context)); }
assert.equal(run().status, 'FRAME', 'A visible compact live video must still provide game frames.');
assert.equal(draw[3], 1024, 'Crop uses native video pixels, not the small CSS preview width.');
assert.equal(canvas.width, 1000);
assert.equal(run().status, 'WAIT_FRAME', 'An unchanged frame must not be encoded again.');
video.currentTime += .1; rect = {width: 240, height: 40};
assert.equal(run().status, 'FRAME');
video.currentTime += .1; rect = {width: 0, height: 0};
assert.equal(run().status, 'WAIT_VIDEO', 'Hidden media is not a visible game player.');
rect = {width: 240, height: 64}; video.paused = true;
assert.equal(run().status, 'WAIT_VIDEO');
video.paused = false; context.location.hostname = 'login.live.com';
assert.equal(run().status, 'NOT_XBOX', 'Login pages must not be captured.');
console.log('Compact Xbox preview preserves source resolution, frame pacing and capture boundaries.');
