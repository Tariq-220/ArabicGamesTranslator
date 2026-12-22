// SPDX-License-Identifier: AGPL-3.0-only
'use strict';
var assert=require('assert'),factory=require('../tv/webos/areas');
function element(tag){return {tag:tag,children:[],style:{},clientWidth:1920,clientHeight:1080,scrollHeight:0,
  appendChild:function(el){el.parentNode=this;this.children.push(el);},
  removeChild:function(el){this.children.splice(this.children.indexOf(el),1);el.parentNode=null;}};}
var doc={createElement:element},host=element('host'),timer=0,callbacks={};
var receiver=factory(host,doc,{setTimeout:function(fn,ms){assert(ms>0&&ms<=30000);callbacks[++timer]=fn;return timer;},clearTimeout:function(id){delete callbacks[id];}});
function packet(id,revision,text){return {id:id,revision:revision,text:text,clear:false,duration:800,fontSize:30,background:72,
  appearance:{align:'right',backdrop:'source',matchSize:true},output:{left:.25,top:.25,right:.75,bottom:.75}};}
var title=packet('map',1,'عنوان المهمة\nالوصف');
title.panel={kind:'map',width:600,height:400,cells:[
  {text:'عنوان المهمة',box:{left:.1,top:.1,right:.9,bottom:.3},heading:true,lineHeight:.05,background:'#161C28',foreground:'#FFFFFF'},
  {text:'الوصف',box:{left:.1,top:.4,right:.9,bottom:.6},lineHeight:.04,background:'#161C28',foreground:'#FFFFFF'},
  {text:'',box:{left:.8,top:.7,right:.9,bottom:.8},role:'field-native'}
]};
assert(receiver.receive(title));assert.strictEqual(host.children.length,1);
assert.strictEqual(host.children[0].children.length,2);
assert.strictEqual(host.children[0].children[0].textContent,'عنوان المهمة');
assert.strictEqual(host.children[0].children[0].style.fontWeight,'700');
assert.strictEqual(host.children[0].style.left,'25%');
assert(receiver.receive(packet('phone',7,'<b>رسالة</b>')));assert.strictEqual(host.children.length,2);
assert.strictEqual(host.children[1].children[0].textContent,'<b>رسالة</b>');
assert.strictEqual(receiver.receive(packet('map',1,'old')),false);
assert(receiver.receive(packet('map',2,'مهمة جديدة')));
assert.strictEqual(host.children.length,2);
assert(!receiver.receive({id:'map',revision:1,clear:true}));assert.strictEqual(host.children.length,2);
assert(receiver.receive({id:'map',revision:3,clear:true}));assert.strictEqual(host.children.length,1);
assert(!receiver.receive(packet('map',2,'late')));
var bad=packet('bad',1,'bad');bad.output.right=2;assert(!receiver.receive(bad));
bad=packet('empty',1,'');assert(!receiver.receive(bad));
var png=packet('overlay',1,'ترجمة');png.panel={image:'iVBORw0KGgoAAAAA',cells:[{text:'ترجمة',box:{left:0,top:0,right:1,bottom:1}}]};
assert(receiver.receive(png));assert.strictEqual(host.children[1].children[0].src,'data:image/png;base64,iVBORw0KGgoAAAAA');
Object.keys(callbacks).forEach(function(id){var fn=callbacks[id];if(fn)fn();});
assert.strictEqual(host.children.length,0);
assert(receiver.receive(packet('map',4,'new')));receiver.clear();assert.strictEqual(host.children.length,0);
assert(!receiver.receive(packet('map',3,'old')));
receiver.reset();assert(receiver.receive(packet('map',1,'new stream')));
console.log('webOS/Tizen areas: independent geometry, heading/body, native-value mask, text safety, revisions, expiry and stream reset passed');
