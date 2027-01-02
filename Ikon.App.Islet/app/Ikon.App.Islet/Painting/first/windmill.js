const thing = { name: "Old Windmill", width: 80, height: 84, lives: "land" };
function paint(t) {
  // Tapered whitewashed tower
  poly([[28,23],[50,23],[61,80],[57,83],[22,83],[18,80]],"stone.3");
  poly([[28,23],[49,23],[57,80],[50,82],[23,82],[20,79]],"white.2");
  poly([[29,25],[39,25],[36,81],[23,81],[21,78]],"white.1");
  poly([[30,26],[34,26],[27,78],[23,78]],"white.0");
  poly([[47,25],[50,25],[60,79],[55,81],[52,78]],"stone.2");
  texture("white",0.15,37);
  // Old masonry footing
  poly([[19,75],[23,77],[52,77],[59,75],[61,80],[56,83],[22,83],[18,80]],"stone.3");
  rect(23,78,29,4,"stone.2");
  rect(24,78,7,1,"stone.1");
  rect(46,78,5,1,"stone.1");
  for (let x of [25,31,48,54]) line(x,79,x+1,82,"stone.4",1);
  // Arched oak door
  ellipse(38,68,7,7,"stone.3");
  rect(31,68,15,14,"stone.3");
  ellipse(38,68,5,5,"wood.4");
  rect(33,68,11,14,"wood.4");
  ellipse(38,69,4,5,"wood.2");
  rect(34,69,9,12,"wood.2");
  for (let x of [35,38,41]) line(x,66,x,80,"wood.3",1);
  rect(34,71,9,1,"wood.4");
  rect(34,78,9,1,"wood.4");
  rect(41,73,2,2,"gold.1");
  rect(31,81,15,2,"stone.1");
  rect(32,81,12,1,"white.2");
  // Windows and shutters
  function windowAt(x,y) {
    rect(x-2,y+1,2,7,"pine.3");
    rect(x+6,y+1,2,7,"pine.4");
    rect(x,y,6,9,"wood.4");
    rect(x+1,y+1,4,6,"lamp");
    rect(x+2,y+1,1,6,"wood.3");
    rect(x+1,y+4,4,1,"wood.3");
    rect(x-1,y+8,8,1,"stone.3");
    rect(x-1,y+7,7,1,"white.0");
  }
  windowAt(30,43);
  windowAt(45,43);
  rect(49,65,5,7,"stone.4");
  rect(50,66,3,5,"lamp");
  rect(51,66,1,5,"wood.3");
  rect(48,72,7,1,"stone.1");
  // Timber gallery with braced supports
  for (let x of [17,26,48,57]) {
    line(x,56,x<38?x+7:x-6,64,"wood.4",2);
  }
  rect(14,55,51,3,"wood.4");
  rect(15,55,48,1,"wood.1");
  for (let x=16;x<=62;x+=5) {
    rect(x,49,2,7,"wood.3");
    rect(x,49,1,6,"wood.1");
  }
  rect(14,49,51,2,"wood.3");
  rect(15,49,48,1,"wood.1");
  // Bell-shaped tiled cap
  rect(24,24,31,4,"wood.4");
  rect(25,24,28,1,"wood.1");
  poly([[19,25],[24,20],[28,13],[36,8],[41,7],[49,12],[54,20],[60,25]],"brick.4");
  poly([[20,24],[26,18],[29,13],[37,8],[41,8],[47,13],[52,21],[58,24]],"brick.2");
  poly([[21,24],[27,17],[30,13],[37,9],[40,8],[35,15],[32,22]],"brick.1");
  poly([[42,9],[48,13],[53,21],[58,24],[48,24],[46,16]],"brick.3");
  line(27,18,50,18,"brick.3",1);
  line(24,22,55,22,"brick.3",1);
  line(30,13,37,9,"brick.0",1);
  rect(37,5,5,4,"wood.4");
  ball(39,5,3,3,"gold");
  // Four cloth sails on rotating oak spars
  const cx=39, cy=38;
  for (let k=0;k<4;k++) {
    const a=2*Math.PI*t+k*Math.PI/2-0.64;
    const c=Math.cos(a), s=Math.sin(a);
    function p(r,b) {
      return [Math.round(cx+r*c-b*s),Math.round(cy+r*s+b*c)];
    }
    function panel(r1,r2,b1,b2,col) {
      poly([p(r1,b1),p(r2,b1),p(r2,b2),p(r1,b2)],col);
    }
    function spar(r1,b1,r2,b2,col,w) {
      const u=p(r1,b1),v=p(r2,b2);
      line(u[0],u[1],v[0],v[1],col,w);
    }
    poly([p(9,0),p(35,0),p(35,8),p(13,6)],"wood.4");
    poly([p(10,1),p(34,1),p(34,7),p(13,5)],"sand.0");
    poly([p(12,1),p(34,1),p(34,3),p(14,3)],"white.0");
    if (k===0) {
      panel(27,34,1,7,"brick.2");
      panel(29,31,1,7,"brick.0");
    } else if (k===2) {
      panel(19,23,2,5,"sand.2");
      spar(19,2,23,2,"wood.2",1);
    }
    for (let r of [13,18,23,28,34]) {
      spar(r,0,r,r<18?6:7,"wood.2",1);
    }
    spar(13,6,35,8,"wood.3",1);
    spar(35,0,35,8,"wood.4",1);
    spar(2,0,36,0,"wood.4",3);
    spar(3,-1,36,-1,"wood.1",1);
    spar(5,0,35,0,"wood.2",1);
  }
  ball(cx,cy,6,6,"wood");
  ellipse(cx,cy,4,4,"wood.4");
  ball(cx,cy,3,3,"gold");
  pixel(cx-1,cy-1,"white.0");
  // Weeds at the foot of the mill
  for (let x of [20,23,55,58]) {
    line(x,82,x-2,79,"leaf.3",1);
    line(x,82,x+1,78,"leaf.2",1);
    pixel(x+1,78,"gold.1");
  }
  outline("ink.4");
}
