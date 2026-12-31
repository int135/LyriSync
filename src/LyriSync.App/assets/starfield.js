// The optional background has no dependency on lyric state or the player.
(() => {
  'use strict';
  const canvas = document.getElementById('background-stars');
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const controls = 'button,input,label,select,textarea,a,[role=button],[role=switch],[role=dialog],.modal,.modal-backdrop,.progress-track,.timeline-seg,.sentence-row';
  let enabled=false, ctx=null, lifetime=null, visible=null;
  let w=0,h=0,stars=[],waves=[],x=0,y=0,tx=0,ty=0;
  let raf=0, timer=0, last=0, elapsed=0;

  function resize() {
    w=Math.max(1,canvas.clientWidth); h=Math.max(1,canvas.clientHeight);
    const d=Math.min(1.5,devicePixelRatio || 1,2100/Math.max(w,h));
    canvas.width=Math.max(1,Math.round(w*d)); canvas.height=Math.max(1,Math.round(h*d));
    ctx.setTransform(d,0,0,d,0,0);
    const count=Math.min(195,Math.max(52,Math.round(w*h/10300)));
    while(stars.length<count) stars.push({u:Math.random(),v:Math.random(),z:Math.random(),p:Math.random()*Math.PI*2});
    stars.length=count; draw();
  }
  function draw() {
    ctx.clearRect(0,0,w,h);
    const t=elapsed*.001;
    for(const {u,v,z,p} of stars) {
      let px=u*w+(Math.sin(t*.16+p)*2+x*13)*z, py=v*h+(Math.cos(t*.12+p)*2+y*10)*z, light=0;
      for(const wave of waves) {
        const age=(elapsed-wave.start)/1400;
        const dx=px-wave.x,dy=py-wave.y,dist=Math.hypot(dx,dy);
        const k=Math.max(0,1-Math.abs(dist-age*220)/74)*(1-age);
        if(dist>.01 && k>0) {px+=dx/dist*k*(5+11*z); py+=dy/dist*k*(5+11*z); light=Math.max(light,k);}
      }
      // Keep the central reading zone a little quieter than the periphery.
      const edge=Math.min(1,Math.hypot((u-.5)*1.7,(v-.5)*1.45));
      ctx.globalAlpha=Math.min(.86,(.23+.28*z+.08*Math.sin(t*.68+p)+.38*light)*(.68+.32*edge));
      ctx.fillStyle=z>.67?'#eee7ff':'#fffaff';
      const r=.58+.90*z+.9*light;
      ctx.beginPath();
      if(z>.65) {
        const a=r*(1.65+.5*z);
        ctx.moveTo(px,py-a); ctx.quadraticCurveTo(px+.16*r,py-.16*r,px+a,py);
        ctx.quadraticCurveTo(px+.16*r,py+.16*r,px,py+a);
        ctx.quadraticCurveTo(px-.16*r,py+.16*r,px-a,py);
        ctx.quadraticCurveTo(px-.16*r,py-.16*r,px,py-a);
      } else ctx.arc(px,py,r,0,Math.PI*2);
      ctx.fill();
    }
    ctx.globalAlpha=1;
  }
  function frame(now) {
    raf=0;
    if(!visible || reduced.matches) return;
    const dt=last?Math.min(80,now-last):0;
    last=now; elapsed+=dt;
    const blend=1-Math.exp(-dt/255);
    x+=(tx-x)*blend; y+=(ty-y)*blend;
    waves=waves.filter(wave=>elapsed-wave.start<1400); draw();
    // Decorative layer has an independent lower refresh rate than karaoke.
    timer=setTimeout(()=>{timer=0; raf=requestAnimationFrame(frame);},25);
  }
  function stop() {
    visible?.abort(); visible=null;
    clearTimeout(timer); cancelAnimationFrame(raf);
    timer=raf=last=tx=ty=x=y=0; waves.length=0;
  }
  function sync() {
    stop();
    if(!enabled || document.hidden) return;
    visible=new AbortController();
    const opts={passive:true,signal:visible.signal};
    window.addEventListener('resize',resize,opts); resize();
    if(reduced.matches) return;
    window.addEventListener('pointermove',e=>{
      if(e.pointerType!=='touch') {tx=2*e.clientX/w-1; ty=2*e.clientY/h-1;}
    },opts);
    document.documentElement.addEventListener('pointerleave',()=>{tx=ty=0;},opts);
    window.addEventListener('pointerdown',e=>{
      if(e.button!==0 || !(e.target instanceof Element) || e.target.closest(controls)) return;
      if(waves.length>=4) waves.shift();
      waves.push({x:e.clientX,y:e.clientY,start:elapsed});
    },opts);
    raf=requestAnimationFrame(frame);
  }
  function setEnabled(value) {
    if(enabled===value) return;
    enabled=value;
    if(!value) {
      stop(); lifetime?.abort(); lifetime=null;
      canvas.hidden=true; canvas.width=canvas.height=1; stars=[];
      return;
    }
    ctx=ctx||canvas.getContext('2d',{alpha:true}); if(!ctx) return;
    canvas.hidden=false; lifetime=new AbortController();
    const opts={signal:lifetime.signal};
    document.addEventListener('visibilitychange',sync,opts);
    reduced.addEventListener('change',sync,opts);
    window.addEventListener('pagehide',stop,opts); window.addEventListener('pageshow',sync,opts);
    sync();
  }
  window.LyriSyncStarfield=Object.freeze({setEnabled});
})();