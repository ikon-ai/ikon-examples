const thing = { name: "Campfire Circle", width: 58, height: 35, lives: "land" };
function paint(t) {
  function seat(x, y, d) {
    const u = x + d * 10, v = y - 13;
    ellipse(u, v, 5, 4, "wood.4");
    ellipse(u, v - 1, 4, 3, "sand.2");
    poly([[x-5,y-1],[u-5,v-1],[u+5,v-1],[x+5,y+1],[x+4,y+4],[x-3,y+4]], "wood.3");
    poly([[x-5,y-1],[u-5,v-1],[u-3,v-4],[u+2,v-4],[x+2,y-4]], "wood.1");
    poly([[x+2,y-4],[u+2,v-4],[u+5,v-1],[x+5,y]], "wood.2");
    line(x-4,y-2,u-4,v-2,"wood.0",1);
    line(x+3,y-2,u+3,v-2,"wood.4",1);
    line(x+4,y+1,u+5,v,"wood.4",1);
    line(x-1,y-3,x+d*4-1,y-8,"wood.2",1);
    line(u-1,v-3,u-d*3-1,v+1,"wood.0",1);
    const k = x+d*6;
    line(k,y-10,k-2,y-13,"wood.3",3);
    line(k-1,y-12,k-2,y-13,"wood.1",1);
    pixel(k-2,y-14,"sand.1");
    ellipse(x,y,5,5,"wood.4");
    ellipse(x,y-1,4,4,"sand.2");
    ellipse(x-1,y-1,3,3,"sand.1");
    ellipse(x,y-1,2,2,"wood.2");
    ellipse(x,y-1,1,1,"sand.1");
    line(x+2,y+2,x+1,y,"wood.3",1);
    pixel(x-2,y-3,"sand.0");
  }
  seat(7,26,1);
  seat(50,27,-1);
  ellipse(29,26,13,6,"stone.4");
  ellipse(29,25,11,5,"ink.3");
  function rock(x,y,a,b) {
    ball(x,y,a,b,"stone");
    line(x-a+1,y-1,x-1,y-b+1,"stone.1",1);
  }
  rock(18,23,3,2);
  rock(22,21,3,2);
  rock(28,20,3,2);
  rock(34,21,3,2);
  rock(39,23,3,2);
  ellipse(29,26,9,4,"brick.4");
  for(let i=0;i<17;i++) {
    let x=22+Math.floor(noise(i,1,47)*15);
    let y=24+Math.floor(noise(i,2,47)*5);
    pixel(x,y,i%3===0?"fire":"brick.2");
  }
  function stick(x,y,u,v) {
    line(x,y,u,v,"wood.4",5);
    line(x,y-1,u,v-1,"wood.2",3);
    line(x,y-2,u,v-2,"wood.1",1);
    ellipse(x,y,2,2,"wood.4");
    ellipse(x,y-1,1,1,"sand.2");
  }
  stick(36,28,22,22);
  stick(22,28,35,22);
  stick(29,29,30,21);
  const a=Math.round(wave(t,2,0));
  const b=Math.round(wave(t,2,0.35));
  const c=Math.round(wave(t,1,0.7));
  poly([[21,24],[20,20],[21,15+b],[24,19],[25,14],[24+a,10],
        [28+a,5+b],[28+a,10],[32,14],[34,12+c],[35,17],
        [38+b,15],[37,21],[35,25],[30,27],[25,26]],"brick.2");
  poly([[22,23],[22,18+c],[25,21],[27,16],[26+a,12],
        [29+a,8+b],[29+a,13],[32,17],[33,20],[36,17+c],
        [35,23],[32,26],[26,26]],"gold.2");
  poly([[24,24],[25,20],[27,22],[29+c,15+b],[32,21],
        [34,20],[33,24],[30,26],[27,26]],"fire");
  poly([[27,25],[29,20+c],[31,25]],"gold.0");
  for(let i=0;i<6;i++) {
    const p=(t+i/6)%1;
    const x=24+Math.round(noise(i,4,19)*10+wave(t,2,i/6));
    const y=18-Math.floor(p*17);
    if(p<0.88) {
      pixel(x,y,i%2?"fire":"gold.1");
      if(i%3===0 && p<0.6) pixel(x,y+1,"brick.1");
    }
  }
  rock(17,26,3,2);
  rock(19,29,3,2);
  rock(24,31,3,2);
  rock(30,32,3,2);
  rock(36,31,3,2);
  rock(40,28,3,2);
  rock(41,25,2,2);
  line(23,29,25,29,"sand.1",1);
  line(29,30,31,30,"sand.1",1);
  pixel(35,29,"gold.1");
  texture("wood",0.18,37);
  texture("stone",0.14,18);
  outline("ink.4");
}
