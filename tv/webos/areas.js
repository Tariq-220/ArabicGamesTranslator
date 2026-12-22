// SPDX-License-Identifier: AGPL-3.0-only
// Experimental receiver for the Windows AreaFrame event. ES5 for older TV engines.
(function(root,factory){
  if(typeof module==='object'&&module.exports)module.exports=factory;
  else root.createDexAreaReceiver=factory;
}(this,function(host,doc,clock){
  'use strict';
  var nodes=Object.create(null),revisions=Object.create(null),count=0;
  var set=clock&&clock.setTimeout||setTimeout, cancel=clock&&clock.clearTimeout||clearTimeout;
  function number(v){return typeof v==='number'&&isFinite(v);}
  function box(v){
    if(!v||!number(v.left)||!number(v.right)||!number(v.top)||!number(v.bottom)||
       v.left<0||v.top<0||v.right>1||v.bottom>1||v.right<=v.left||v.bottom<=v.top)return null;
    return v;
  }
  function place(el,b){
    el.style.left=b.left*100+'%';el.style.top=b.top*100+'%';
    el.style.width=(b.right-b.left)*100+'%';el.style.height=(b.bottom-b.top)*100+'%';
  }
  function color(v){return typeof v==='string'&&/^#[0-9a-f]{6}$/i.test(v)?v:null;}
  function alpha(bg,opacity){
    if(!bg)return 'rgba(10,10,12,'+opacity+')';
    return 'rgba('+parseInt(bg.slice(1,3),16)+','+parseInt(bg.slice(3,5),16)+','+
      parseInt(bg.slice(5,7),16)+','+opacity+')';
  }
  function clamp(n,min,max){return Math.max(min,Math.min(max,n));}
  function remove(id){
    var current=nodes[id];if(!current)return;
    cancel(current.timer);if(current.el.parentNode===host)host.removeChild(current.el);
    delete nodes[id];count--;
  }
  function clear(){Object.keys(nodes).forEach(remove);}
  function reset(){clear();revisions=Object.create(null);}
  function addText(parent,value,b,appearance,cell,packet,pixelHeight,image){
    var node=doc.createElement('div');node.className='dex-area-cell';
    node.textContent=value; // Never interpret incoming strings as markup.
    place(node,b);
    var font=number(packet.fontSize)?packet.fontSize:28;
    if(cell&&appearance.matchSize!==false&&number(cell.lineHeight)&&cell.lineHeight>0)
      font=cell.lineHeight*pixelHeight;
    else font*=((host.clientWidth||1920)/1920);
    font=clamp(Math.round(font),10,100);
    node.style.fontSize=font+'px';node.style.fontWeight=cell&&cell.heading?'700':'600';
    node.style.textAlign=appearance.align==='left'||appearance.align==='center'?
      appearance.align:'right';
    node.style.color=color(cell&&cell.foreground)||'#FFFFFF';
    var opacity=number(packet.background)?clamp(packet.background,0,100)/100:.72;
    if(appearance.backdrop!=='none'&&!image)
      node.style.background=alpha(color(cell&&cell.background),opacity);
    if(cell&&cell.bubble||appearance.backdrop==='rounded')node.style.borderRadius='8px';
    if(appearance.outline===false)node.style.textShadow='none';
    // Flexbox centers short content; keep long paragraphs readable and within bounds.
    if(appearance.vertical==='top')node.style.justifyContent='flex-start';
    else if(appearance.vertical==='bottom')node.style.justifyContent='flex-end';
    parent.appendChild(node);
    return {el:node,size:font};
  }
  function receive(packet){
    if(!packet||typeof packet.id!=='string'||!/^[a-zA-Z0-9_-]{1,80}$/.test(packet.id)||
       !number(packet.revision)||packet.revision<0||Math.floor(packet.revision)!==packet.revision)return false;
    var id=packet.id;
    if(revisions[id]!==undefined&&packet.revision<=revisions[id])return false;
    if(revisions[id]===undefined&&Object.keys(revisions).length>=128)return false;
    if(packet.clear===true){revisions[id]=packet.revision;remove(id);return true;}
    var output=box(packet.output);
    if(!output||!number(packet.duration)||packet.duration<=0)return false;
    var panel=packet.panel,appearance=packet.appearance||{},cells=panel&&panel.cells;
    var root=doc.createElement('div');root.className='dex-area';place(root,output);
    var image=panel&&typeof panel.image==='string'&&panel.image.length<=4000000&&
      /^iVBORw0KGgo[A-Za-z0-9+/=]*$/.test(panel.image);
    if(image){
      var img=doc.createElement('img');img.className='dex-area-image';img.src='data:image/png;base64,'+panel.image;
      root.appendChild(img);
    }
    var h=(host.clientHeight||1080)*(output.bottom-output.top),labels=[];
    if(Array.isArray(cells)&&cells.length){
      cells.slice(0,64).forEach(function(c){
        var b=c&&box(c.box);
        if(b&&typeof c.text==='string'&&c.text.trim()&&c.text.length<=4000)
          labels.push(addText(root,c.text,b,appearance,c,packet,h,image));
      });
    }else if(typeof packet.text==='string'&&packet.text.trim()&&packet.text.length<=8000){
      labels.push(addText(root,packet.text,{left:0,top:0,right:1,bottom:1},appearance,null,packet,h,false));
    }
    if(!labels.length)return false; // Never cover native game text without a translation.
    if(!nodes[id]&&count>=16)return false;
    revisions[id]=packet.revision;remove(id);
    host.appendChild(root);count++;
    labels.forEach(function(label){
      while(label.el.clientHeight>0&&label.el.scrollHeight>label.el.clientHeight+1&&label.size>10){
        label.size-=2;label.el.style.fontSize=label.size+'px';
      }
    });
    var current={el:root,timer:null};
    nodes[id]=current;
    current.timer=set(function(){if(nodes[id]===current)remove(id);},clamp(packet.duration,1,30000));
    return true;
  }
  return {receive:receive,clear:clear,reset:reset};
}));
