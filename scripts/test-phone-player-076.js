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
context.location.hostname = 'www.xbox.com';
const thumbnail = {...video, videoWidth: 160, videoHeight: 90};
context.document.querySelectorAll = () => [thumbnail, video];
video.currentTime += .1;
assert.equal(run().status, 'FRAME');
assert.equal(draw[0], video, 'An extra live thumbnail must not suppress the gameplay stream.');
assert.equal(run().status, 'WAIT_FRAME');

context.window.__arabicCardsFull = true;
const editorFrame = run();
assert.equal(editorFrame.status, 'FRAME', 'Opening the editor refreshes even a stationary frame.');
assert.equal(editorFrame.full, true);
assert.equal(editorFrame.aspect, 16 / 9);
assert.equal(draw[3], 1280);
assert.equal(draw[4], 720);
assert.equal(run().status, 'WAIT_FRAME');

// A locked Xbox session can still read its decoded video even when WebView reports no layout box.
rect = {width: 0, height: 0};
assert.equal(run().status, 'WAIT_VIDEO');
context.window.__arabicLocked = true;
assert.equal(run().status, 'FRAME', 'Entering lock refreshes the frame even before the playback counter advances.');
assert.equal(draw[0], video);
assert.equal(run().status, 'WAIT_FRAME');
video.paused = true;
assert.equal(run().status, 'WAIT_VIDEO', 'A lock must not turn a paused video into a live source.');
context.window.__arabicWakeRecovery = true;
let recoveryAttempts = 0;
video.play = () => { recoveryAttempts++; video.paused = false; video.currentTime += .1; return Promise.resolve(); };
assert.equal(run().status, 'FRAME', 'A notification wake on the lock screen can resume the same game video.');
assert.equal(recoveryAttempts, 1);
assert.equal(canvas.width, 1100, 'Locked full frames use the lower capture size.');
context.window.__arabicLocked = false;
context.window.__arabicStatusOnly = true;
rect = {width: 240,height: 64};
assert.equal(run().status, 'VIDEO_READY');
context.document.querySelectorAll = () => [];
let probeAt = Date.now();
context.Date = {now: () => probeAt};
context.document.body = {innerText: 'تعذر بدء جلسة بث اللعبة. تحقق من اتصالك بالإنترنت وحاول مجددًا.'};
assert.equal(run().status, 'SESSION_FAILED');
probeAt += 900;
context.document.body = {innerText: "We couldn't start your streaming session. Try again."};
assert.equal(run().status, 'SESSION_FAILED');
probeAt += 900;
context.document.body = {innerText: 'Choose your Xbox console'};
assert.equal(run().status, 'WAIT_VIDEO');

context.document.querySelectorAll = () => [video];
context.window.__arabicStatusOnly = false;
context.window.__arabicCardsFull = true;
let encodeCalls = 0, finishEncode;
canvas.toBlob = callback => { encodeCalls++; finishEncode = callback; };
context.FileReader = class {
  readAsDataURL() { this.result = 'data:image/jpeg;base64,AA=='; this.onloadend(); }
};
video.currentTime += .1;
assert.equal(run().status, 'WAIT_CAPTURE');
assert.equal(run().status, 'WAIT_CAPTURE');
assert.equal(encodeCalls, 1);
finishEncode({size: 4});
const asyncFrame = run();
assert.equal(asyncFrame.status, 'FRAME');
assert.equal(asyncFrame.full, true);
assert.equal(asyncFrame.aspect, 16 / 9);
assert.equal(encodeCalls, 1);
video.currentTime += .1;
assert.equal(run().status, 'WAIT_CAPTURE');
assert.equal(encodeCalls, 2);
probeAt += 500;
finishEncode({size: 4});
assert.equal(run().status, 'WAIT_FRAME', 'A delayed JPEG must not be read after the scene has moved on.');
video.currentTime += .1;
assert.equal(run().status, 'WAIT_CAPTURE');
probeAt += 359;
assert.equal(run().status, 'WAIT_CAPTURE', 'A healthy asynchronous encode keeps its budget.');
probeAt += 1;
const recovered = run();
assert.equal(recovered.status, 'FRAME', 'A lost encoder callback must not stall the live capture for a second.');
assert.equal(recovered.ageMs, 0, 'Recovery makes a fresh frame rather than using the timed-out image.');
finishEncode({size: 4});
assert.equal(run().status, 'WAIT_FRAME', 'A late callback must not replace the recovery frame.');
probeAt += 3001;
video.currentTime += .1;
assert.equal(run().status, 'WAIT_CAPTURE', 'A renderer recovers asynchronous capture after the bounded cooldown.');
finishEncode({size: 4});
assert.equal(run().status, 'FRAME');

video.srcObject = {...video.srcObject};
video.currentTime += .1;
assert.equal(run().status, 'WAIT_CAPTURE');
const beforeDrain = encodeCalls;
context.window.__arabicDrainOnly = true;
context.window.__arabicCardsFull = false;
assert.equal(run().status, 'WAIT_CAPTURE');
finishEncode({size: 4});
assert.equal(run().status, 'FRAME', 'A drain poll returns the already encoded full frame.');
assert.equal(encodeCalls, beforeDrain, 'Draining does not draw or encode an additional frame.');
context.window.__arabicDrainOnly = false;
const beforeLock = encodeCalls;
context.window.__arabicLocked = true;
video.currentTime += .1;
assert.equal(run().status, 'FRAME', 'Lock-screen capture delivers a frame without a background FileReader callback.');
assert.equal(encodeCalls, beforeLock);

const replaced = {...video, currentTime: 1, getBoundingClientRect: () => ({width: 0, height: 0})};
context.document.querySelectorAll = () => [replaced];
assert.equal(run().status, 'FRAME', 'A replaced video element can resume its already known stream at lock.');
assert.equal(draw[0], replaced);
const reconnected = {...video, srcObject: {getVideoTracks: () => [{readyState: 'live'}]}, currentTime: .2};
context.document.querySelectorAll = () => [reconnected];
assert.equal(run().status, 'FRAME', 'A visible live stream can recover after reconnecting while the screen is locked.');
assert.equal(draw[0], reconnected);
const unrelatedHidden = {...replaced, srcObject: {getVideoTracks: () => [{readyState: 'live'}]}};
context.document.querySelectorAll = () => [unrelatedHidden];
assert.equal(run().status, 'WAIT_VIDEO', 'An unrelated hidden stream must not be adopted at lock.');


{
  let ts=20000, queries=0, layouts=0, encodes=0;
  const playing=()=>({isConnected:true,paused:false,readyState:2,videoWidth:1280,videoHeight:720,currentTime:1,
    srcObject:{getVideoTracks:()=>[{readyState:'live'}]},getBoundingClientRect:()=>{layouts++;return {width:100,height:100};}});
  let lockedVideo=playing();
  const lockedContext={
    location:{hostname:'www.xbox.com'},window:{__arabicLocked:true},Date:{now:()=>ts},
    document:{querySelectorAll:()=>{queries++;return [lockedVideo];},createElement:()=>({
      getContext:()=>({drawImage:()=>{ts+=3;}}),toDataURL:()=>{encodes++;ts+=8;return 'data:image/jpeg;base64,AA==';}
    })}
  };
  const poll=()=>JSON.parse(vm.runInNewContext(code,lockedContext));
  assert.equal(poll().ageMs,11,'Locked frame age includes drawing and encoding');
  assert.equal(poll().status,'WAIT_FRAME');
  assert.equal(queries,1);assert.equal(layouts,1);assert.equal(encodes,1);
  lockedVideo.currentTime+=.1;
  assert.equal(poll().status,'FRAME');
  assert.equal(queries,1,'Stable same stream skips document scanning');
  ts+=900;
  assert.equal(poll().status,'WAIT_FRAME');
  assert.equal(queries,2,'Periodic discovery remains available during lock');
  lockedVideo.isConnected=false;
  lockedVideo=playing();
  assert.equal(poll().status,'FRAME','Detached video immediately falls back to a visible replacement');
  assert.equal(queries,3);assert.equal(layouts,2);
}
