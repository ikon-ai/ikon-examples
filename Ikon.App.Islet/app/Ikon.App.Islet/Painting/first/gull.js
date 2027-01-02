const thing = { name: "Seagull", width: 34, height: 25, lives: "flies" };
function paint(t) {
  const flap = Math.cos(t * Math.PI * 2);
  const y = 12 + Math.round(wave(t, 1, 0.25));
  const rise = Math.round(9 * flap);
  const bend = Math.round(4 * flap);
  const reach = Math.round(2 * (1 - Math.abs(flap)));

  // The far wing
  const a = 21 + reach, b = y - 2 - rise;
  const c = 21, d = y - 3 - bend;
  poly([[13,y],[15,y-4],[c,d],[a+5,b],[a+4,b+2],
        [a+1,b+4],[20,d+4],[19,y+2]], "stone.2");
  poly([[c,d],[a+5,b],[a+4,b+2],[a+1,b+4],
        [a+2,b+1],[c-1,d+2]], "ink.3");
  line(15,y-4,c,d,"white.2",1);
  pixel(a+3,b+1,"white.1");

  // Forked tail and tucked feet
  poly([[12,y-1],[2,y-3],[4,y],[1,y+1],
        [5,y+3],[13,y+3]], "white.2");
  line(3,y-2,10,y,"white.0",1);
  line(4,y+1,10,y+2,"stone.1",1);
  line(13,y+4,8,y+5,"gold.3",1);
  line(8,y+5,6,y+4,"gold.2",1);

  // White breast and pearl-grey mantle
  ball(16,y+1,10,4,"white");
  poly([[6,y],[11,y-3],[18,y-3],[22,y-1],
        [18,y+1],[11,y+2]],"stone.1");
  line(9,y-1,15,y-3,"white.1",1);
  ellipse(23,y,4,4,"white.1");
  ball(25,y-2,4,4,"white");
  line(22,y+1,24,y+2,"white.0",1);

  // Hooked yellow bill
  poly([[28,y-3],[31,y-2],[32,y-1],[32,y],
        [30,y],[28,y-1]],"gold.2");
  line(28,y-3,31,y-2,"gold.0",1);
  pixel(31,y,"brick.2");
  pixel(29,y-1,"gold.4");
  rect(25,y-4,2,2,"ink.4");
  pixel(25,y-4,"white.0");

  // Near wing, bent at the wrist
  const u = 11 - reach, v = y - 2 - bend;
  const x = 3 - Math.round(reach / 2), z = y - 1 - rise;
  const s = flap >= 0 ? 1 : -1;
  poly([[20,y-2],[16,y-4],[u,v-2],[x,z-1],
        [x+1,z+2*s],[x+4,z+3*s],[u,v+4],
        [15,y+2],[18,y+1]],"stone.2");
  poly([[19,y-2],[16,y-4],[u,v-2],[x+2,z],
        [u,v+1],[15,y+1]],"white.2");
  poly([[x,z-1],[x+3,z],[u-1,v-1],[u-2,v+1],
        [x+5,z+3*s],[x+3,z+3*s],[x+4,z+2*s],
        [x+1,z+2*s]],"ink.3");
  line(x,z-1,x+3,z,"ink.4",1);
  line(u,v-2,16,y-4,"white.0",1);
  line(16,y-4,19,y-2,"white.1",1);
  line(u,v+2,14,y+1,"stone.3",1);
  pixel(x+1,z,"white.0");
  pixel(x+3,z+2*s,"white.1");
  outline("ink.4");
}
