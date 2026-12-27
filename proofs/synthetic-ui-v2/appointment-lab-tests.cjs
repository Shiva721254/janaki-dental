"use strict";
const fs=require("node:fs");
const path=require("node:path");
const vm=require("node:vm");
const assert=require("node:assert/strict");
const test=require("node:test");
const html=fs.readFileSync(path.join(__dirname,"appointment-lab.html"),"utf8");
const scripts=[...html.matchAll(/<script(?: [^>]*)?>([\s\S]*?)<\/script>/g)].map(match=>match[1]);
const sandbox={module:{exports:{}}};
vm.runInNewContext(scripts[0],sandbox);
const L=sandbox.module.exports;
function candidate(overrides={}){
  return {id:"LAB-05",date:L.DEMO_DAY,time:"11:00",duration:30,patient:"JD-1001",treatment:"T01",chair:1,...overrides};
}
function rejection(row){
  const original=L.seed();
  const result=L.book(original,row);
  assert.notEqual(result.error,"");
  assert.equal(result.rows,original);
  return result.error;
}
test("inline source parses and CSP blocks external connections and form submission",()=>{
  assert.equal(scripts.length,2);
  for(const script of scripts)new vm.Script(script);
  assert.match(html,/connect-src 'none'; form-action 'none'/);
  assert.doesNotMatch(html,/\b(?:fetch|XMLHttpRequest|WebSocket|EventSource|sendBeacon|localStorage|sessionStorage|indexedDB|serviceWorker)\b/);
});
test("shared fictional patients, catalogue and demo date",()=>{
  assert.equal(L.DEMO_DAY,"2026-12-27");
  assert.equal(JSON.stringify(L.PATIENTS),JSON.stringify([["JD-1001","Demo Patient A"],["JD-1002","Demo Patient B"],["JD-1003","Demo Patient C"],["JD-1004","Demo Patient D"]]));
  assert.equal(JSON.stringify(L.TREATMENTS),JSON.stringify([["T01","Consultation",30,500],["T02","Cleaning",45,1500],["T03","Filling",45,2000],["T04","Follow-up",20,300]]));
});
test("day filter does not mutate stored appointments",()=>{
  const rows=L.seed();
  assert.equal(L.dailyAgenda(rows,L.DEMO_DAY).length,4);
  assert.equal(L.dailyAgenda(rows,"2026-12-28").length,0);
  assert.equal(rows.length,4);
});
test("date parsing and day boundary",()=>{
  assert.equal(L.validDate("2026-02-29"),false);
  assert.equal(L.validDate("2028-02-29"),true);
  assert.equal(L.shiftDate(L.DEMO_DAY,1),"2026-12-28");
  assert.equal(L.shiftDate("2099-12-31",1),"2099-12-31");
});
test("valid booking stores in memory only, without mutating input",()=>{
  const rows=L.seed();
  const result=L.book(rows,candidate());
  assert.equal(result.error,"");
  assert.equal(rows.length,4);
  assert.equal(result.rows.length,5);
  assert.equal(result.rows[4].status,"scheduled");
  assert.equal(L.seed().length,4);
});
test("reject malformed and invalid date/time/chair/patient/treatment",()=>{
  for(const input of [{date:"2026-02-30"},{time:"24:00"},{time:"09:02"},{chair:3},{patient:"UNKNOWN"},{treatment:"UNKNOWN"}])rejection(candidate(input));
});
test("reject duration outside 15–120 whole five-minute increments",()=>{
  for(const duration of [0,14,121,125,-10,17,15.5,NaN])assert.match(rejection(candidate({duration})),/Duration/);
});
test("duration minimum and maximum accepted; exact 17:00 end accepted",()=>{
  for(const duration of [15,120])assert.equal(L.book([],candidate({duration})).error,"");
  assert.equal(L.book([],candidate({time:"16:30"})).error,"");
});
test("out of operating hours rejected",()=>{
  for(const time of ["08:55","17:00","16:50"])assert.match(rejection(candidate({time})),/clinic hours/);
});
test("chair conflict rejected; other chair is allowed with distinct patient",()=>{
  assert.match(rejection(candidate({time:"09:50",patient:"JD-1004"})),/chair already occupied/);
  assert.equal(L.book(L.seed(),candidate({time:"09:15",chair:2,patient:"JD-1004"})).error,"");
});
test("same patient overlaps across chairs rejected",()=>{
  assert.match(rejection(candidate({time:"09:15",chair:2})),/same demo patient/);
});
test("back-to-back booking accepted",()=>{
  assert.equal(L.book(L.seed(),candidate({time:"09:30",duration:15})).error,"");
});
test("cancelled booking releases chair and patient",()=>{
  const result=L.changeStatus(L.seed(),"LAB-02","cancelled");
  assert.equal(result.error,"");
  assert.equal(L.book(result.rows,candidate({time:"09:45",patient:"JD-1002"})).error,"");
});
test("status lifecycle and terminal states enforced",()=>{
  const check=L.changeStatus(L.seed(),"LAB-02","checked-in");
  assert.equal(check.error,"");
  const done=L.changeStatus(check.rows,"LAB-02","completed");
  assert.equal(done.error,"");
  assert.notEqual(L.changeStatus(done.rows,"LAB-02","scheduled").error,"");
  assert.notEqual(L.changeStatus(L.seed(),"LAB-02","completed").error,"");
});
test("unknown ID and terminal cancellation rejected",()=>{
  assert.notEqual(L.changeStatus(L.seed(),"MISSING","cancelled").error,"");
  assert.notEqual(L.changeStatus(L.seed(),"LAB-01","cancelled").error,"");
});
test("scheduled reschedule excludes self; failed reschedule retains original",()=>{
  const rows=L.seed();
  const old=rows.find(row=>row.id==="LAB-02");
  assert.equal(L.reschedule(rows,old).error,"");
  const blocked=L.reschedule(rows,{...old,time:"09:00"});
  assert.match(blocked.error,/Conflict/);
  assert.equal(blocked.rows,rows);
  assert.equal(old.time,"09:45");
});
test("successful reschedule preserves ID/status and leaves input unchanged",()=>{
  const rows=L.seed();
  const saved=L.reschedule(rows,{...rows[1],time:"12:00"});
  assert.equal(saved.error,"");
  assert.equal(saved.rows[1].id,"LAB-02");
  assert.equal(saved.rows[1].status,"scheduled");
  assert.equal(rows[1].time,"09:45");
});
test("non-scheduled reschedule and duplicate appointment blocked",()=>{
  assert.notEqual(L.reschedule(L.seed(),L.seed()[0]).error,"");
  assert.notEqual(L.book(L.seed(),L.seed()[0]).error,"");
});
