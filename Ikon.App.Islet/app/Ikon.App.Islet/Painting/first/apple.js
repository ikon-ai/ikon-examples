const thing = { name: "Old Apple Tree", width: 60, height: 56, lives: "land" };
function paint(t) {
  const sway = Math.round(wave(t, 2, 0));
  const bark = "wood.4";
  function bough(points, w) {
    for (let i = 1; i < points.length; i++) {
      let a = points[i-1], b = points[i];
      line(a[0], a[1], b[0], b[1], bark, w);
      line(a[0], a[1]-1, b[0], b[1]-1, "wood.2", Math.max(1,w-2));
    }
  }
  function leaves(x,y,r,h) {
    ball(x,y,r,h,"leaf");
    ball(x-r+3,y+1,4,4,"leaf");
    ball(x+2,y-h+2,5,4,"leaf");
  }
  ball(26,19,18,11,"pine");
  ball(42,17,13,10,"pine");
  ball(12,20,9,9,"pine");
  bough([[20,38],[17,28],[10,23],[8,16]],6);
  bough([[18,32],[25,22],[27,13]],6);
  bough([[24,24],[36,17],[40,10]],4);
  bough([[20,34],[29,28],[38,26],[48,25],[54,20]],5);
  bough([[46,25],[49,19],[48,15]],3);
  bough([[32,27],[34,23],[33,19]],3);
  poly([[6,54],[13,50],[16,44],[16,37],[13,29],[17,29],
        [21,33],[27,28],[30,30],[24,37],[23,44],[26,50],
        [33,54],[23,54],[20,52],[17,55],[9,55]],bark);
  poly([[7,54],[14,49],[17,43],[17,36],[15,31],[19,34],
        [22,35],[27,31],[22,39],[21,46],[24,51],[28,53],
        [21,51],[19,48],[15,53]],"wood.2");
  poly([[9,53],[15,49],[18,43],[18,36],[20,38],[19,45],
        [17,50]],"wood.1");
  line(22,41,22,47,"wood.3",1);
  line(22,47,25,51,"wood.3",1);
  line(18,49,14,54,"wood.4",1);
  ellipse(19,39,3,4,"wood.3");
  ellipse(19,39,2,3,"wood.4");
  pixel(18,37,"wood.1");
  pixel(19,42,"wood.1");
  line(29,28,38,25,"wood.1",1);
  line(38,25,47,24,"wood.1",1);
  for (let x of [38,48]) {
    line(x,25,x+sway,46,"wood.4",2);
    line(x,25,x+sway,45,"sand.1",1);
    rect(x-1,24,3,2,"sand.2");
    pixel(x-1,24,"sand.0");
    rect(x+sway-1,44,3,2,"wood.3");
  }
  poly([[35+sway,45],[49+sway,45],[51+sway,47],[36+sway,47]],"wood.1");
  rect(36+sway,47,15,2,"wood.4");
  rect(36+sway,47,13,1,"wood.2");
  line(36+sway,45,48+sway,45,"sand.1",1);
  pixel(38+sway,46,"ink.3");
  pixel(48+sway,46,"ink.3");
  leaves(12,17,9,8);
  leaves(22,12,11,9);
  leaves(32,11,10,9);
  leaves(43,14,10,8);
  leaves(51,18,6,6);
  leaves(10,23,7,6);
  leaves(23,21,9,7);
  leaves(35,18,8,6);
  ball(17,14,7,5,"leaf");
  ball(30,8,7,5,"leaf");
  ball(46,12,5,4,"leaf");
  texture("leaf",0.24,31);
  for (let p of [[7,15],[15,10],[21,6],[28,10],[36,6],[41,12],
                 [49,15],[5,22],[13,20],[19,18],[29,17],[36,15],
                 [24,24],[51,20],[32,20]]) {
    let x=p[0],y=p[1];
    line(x,y,x+2,y-1,"leaf.0",1);
    pixel(x+3,y,"leaf.1");
  }
  function apple(x,y) {
    line(x,y-1,x+1,y-3,"wood.4",1);
    line(x+1,y-2,x+3,y-3,"pine.2",1);
    ellipse(x,y,2,2,"brick.4");
    rect(x-2,y-1,5,2,"brick.2");
    rect(x-1,y,3,2,"brick.2");
    pixel(x-1,y-1,"brick.0");
    pixel(x,y-2,"wood.3");
    pixel(x+1,y+1,"brick.3");
  }
  for (let p of [[9,18],[18,12],[28,6],[36,13],[46,17],
                 [14,25],[24,21],[31,16],[40,21],[53,20],[21,8]]) {
    apple(p[0],p[1]);
  }
  for (let x of [7,11,26,30]) {
    line(x,54,x-2,51,"pine.2",1);
    line(x,54,x+1,50,"leaf.2",1);
    pixel(x+1,53,"leaf.1");
  }
  apple(30,52);
  outline("ink.4");
}
