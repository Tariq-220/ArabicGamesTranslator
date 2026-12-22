// SPDX-License-Identifier: AGPL-3.0-only
// Independent implementation of Dex's existing AGTV v1 LAN pairing protocol.
'use strict';
var crypto=require('crypto');
function privateIp(ip){
  if(!/^\d{1,3}(\.\d{1,3}){3}$/.test(ip))return false;
  var p=ip.split('.').map(Number);if(p.some(function(n){return n>255;}))return false;
  return p[0]===10||p[0]===192&&p[1]===168||p[0]===172&&p[1]>=16&&p[1]<=31;
}
function code(){
  var n;do{n=crypto.randomBytes(4).readUInt32BE(0);}while(n>=4200000000);
  return ('00000000'+(n%100000000)).slice(-8);
}
function proof(code,nonce,salt,purpose){
  return crypto.createHmac('sha256',code).update(nonce+'|'+salt+'|'+purpose,'ascii').digest('hex');
}
function equal(a,b){
  // Fixed-length lowercase hex input; compatible with early webOS Node releases.
  if(a.length!==b.length)return false;
  var diff=0;for(var i=0;i<a.length;i++)diff|=a.charCodeAt(i)^b.charCodeAt(i);
  return diff===0;
}
function Session(options){
  options=options||{};
  this.code=options.code||code();this.salt=options.salt||crypto.randomBytes(16).toString('hex');
  this.now=options.now||Date.now;this.expires=this.now()+300000;
  this.challenges=Object.create(null);this.count=0;this.badProofs=0;this.used=false;
}
Session.prototype.receive=function(data,remote){
  if(this.used||this.now()>=this.expires||!remote||!privateIp(remote.address)||data.length>256)return null;
  var p=data.toString('ascii').split(' '),key=remote.address+':'+remote.port;
  if(p.length<2||! /^[a-f0-9]{32}$/.test(p[1]))return null;
  if(p.length===2&&p[0]==='AGTV_DISCOVER_V1'){
    if(!this.challenges[key]){if(this.count>=16)return null;this.count++;}
    this.challenges[key]=p[1];
    return {reply:'AGTV_CHALLENGE_V1 '+p[1]+' '+this.salt};
  }
  // PC only in this build. Phone uses its own authenticated HTTP relay and
  // area-packet renderer, which the present LG web receiver has not validated.
  if(p.length!==4||p[0]!=='AGTV_AUTH_V1'||this.challenges[key]!==p[1]||
     !/^[0-9]{1,5}$/.test(p[2])||! /^[a-f0-9]{64}$/.test(p[3])||this.badProofs>=20)return null;
  var port=Number(p[2]);if(port<1||port>65535)return null;
  var expected=proof(this.code,p[1],this.salt,p[2]);
  if(!equal(expected,p[3])){this.badProofs++;return null;}
  this.used=true;
  return {reply:'AGTV_OK_V1 '+p[1]+' '+proof(this.code,p[1],this.salt,'ok'),address:'http://'+remote.address+':'+port};
};
module.exports={Session:Session,proof:proof,privateIp:privateIp};
