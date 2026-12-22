// SPDX-License-Identifier: AGPL-3.0-only
'use strict';
var assert=require('assert'),p=require('../tv/webos-service/pairing');
var code='04267180',nonce='0123456789abcdef0123456789abcdef',salt='abcdef0123456789abcdef0123456789';
var remote={address:'192.168.1.72',port:49999},at=10;
function session(){return new p.Session({code:code,salt:salt,now:function(){return at;}});}
function discover(s,from){return s.receive(Buffer.from('AGTV_DISCOVER_V1 '+nonce),from||remote);}
function auth(s,proof,from){return s.receive(Buffer.from('AGTV_AUTH_V1 '+nonce+' 8787 '+proof),from||remote);}
var s=session();
assert.strictEqual(discover(s).reply,'AGTV_CHALLENGE_V1 '+nonce+' '+salt);
assert.strictEqual(auth(s,'a'.repeat(64)),null);
var expected=p.proof(code,nonce,salt,'8787');
assert.strictEqual(auth(s,expected,{address:'192.168.1.73',port:49999}),null);
assert.strictEqual(auth(s,expected,{address:remote.address,port:50000}),null);
assert.strictEqual(discover(s,{address:'8.8.8.8',port:49999}),null);
assert.strictEqual(discover(s,{address:'192.168.1.999',port:49999}),null);
assert.strictEqual(s.receive(Buffer.from('AGTV_AUTH_V1 '+nonce+' 8787 '+p.proof(code,nonce,salt,'8787|phone')+' phone'),remote),null);
var result=auth(s,expected);
assert.strictEqual(result.address,'http://192.168.1.72:8787');
assert.strictEqual(result.reply,'AGTV_OK_V1 '+nonce+' '+p.proof(code,nonce,salt,'ok'));
assert.strictEqual(auth(s,expected),null);
s=session();discover(s);at+=300001;assert.strictEqual(auth(s,expected),null);
s=session();discover(s);for(var i=0;i<20;i++)assert.strictEqual(auth(s,'0'.repeat(64)),null);
assert.strictEqual(auth(s,expected),null);
assert.strictEqual(p.proof(code,nonce,salt,'8787'), '185283db71eb4cca4a05eb56a2eacfc7fd0d4feb29a1c13b7f1aafe877c84fd9');
console.log('LG AGTV code pairing: private addresses, nonce/endpoint binding, expiry, replay/wrong code and phone isolation passed');

// Exercise the actual service adapter with a mocked LG Luna subscription and
// UDP socket. No device, external network or privileged TV service required.
var fs=require('fs'),vm=require('vm'),path=require('path'),EventEmitter=require('events').EventEmitter;
var register,created=[],timers={};var nextTimer=0;
function FakeService(name){assert.strictEqual(name,'com.gametranslator.tv.pairing');this.register=function(command,start,stop){assert.strictEqual(command,'pair');register={start:start,stop:stop};};}
function Socket(){EventEmitter.call(this);this.sent=[];this.closed=false;}
Socket.prototype=Object.create(EventEmitter.prototype);
Socket.prototype.bind=function(port,host,done){assert.strictEqual(port,8789);assert.strictEqual(host,'0.0.0.0');done();};
Socket.prototype.send=function(data,offset,len,port,host,done){this.sent.push({body:data.slice(offset,offset+len).toString(),port:port,host:host});done();};
Socket.prototype.close=function(){this.closed=true;};
var servicePath=path.join(__dirname,'../tv/webos-service/service.js');
vm.runInNewContext(fs.readFileSync(servicePath,'utf8'),{
  require:function(name){if(name==='webos-service')return FakeService;
    if(name==='dgram')return {createSocket:function(){var socket=new Socket();created.push(socket);return socket;}};
    if(name==='./pairing')return p;throw Error(name);},
  Buffer:Buffer, setTimeout:function(fn){timers[++nextTimer]=fn;return nextTimer;},
  clearTimeout:function(id){delete timers[id];}
});
var responses=[],message={isSubscription:true,uniqueToken:'test',respond:function(value){responses.push(value);}};
register.start(message);assert(/^[0-9]{8}$/.test(responses[0].code));
var serviceCode=responses[0].code, serviceSocket=created[0];
serviceSocket.emit('message',Buffer.from('AGTV_DISCOVER_V1 '+nonce),remote);
var challenge=serviceSocket.sent[0].body.split(' '),wireSalt=challenge[2];
assert.strictEqual(challenge[0],'AGTV_CHALLENGE_V1');assert.strictEqual(challenge[1],nonce);
serviceSocket.emit('message',Buffer.from('AGTV_AUTH_V1 '+nonce+' 8787 '+p.proof(serviceCode,nonce,wireSalt,'8787')),remote);
assert.strictEqual(responses[1].address,'http://192.168.1.72:8787');assert(serviceSocket.closed);
assert.strictEqual(serviceSocket.sent[1].body,'AGTV_OK_V1 '+nonce+' '+p.proof(serviceCode,nonce,wireSalt,'ok'));
register.start(message);assert(!created[1].closed);register.stop(message);assert(created[1].closed);
register.start(message);var timeout=Object.keys(timers)[0];timers[timeout]();assert(created[2].closed);
console.log('LG service adapter: code subscription, authenticated UDP reply, cancel and expiry passed');
