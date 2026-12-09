import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {test} from 'node:test';
import {timelineRows} from './wwwroot/workbench-field-timeline.js';

test('search resolves live shot names and order without changing a row or confusing date digits with a shot',()=>{
 const first=randomUUID(),second=randomUUID(),missing=randomUUID();
 const state={blocks:[{id:first,kind:'shot',text:'回望'},{id:second,kind:'shot',text:'衣料纹路'}],order:[first,second]};
 const call=(name,shots,archive='活动')=>({id:randomUUID(),cells:{name,shots,archive,date:'2026-02-02',start:'10:02'}});
 const target=call('局部确认',`${second.toUpperCase()}, ${second}`),another=call('核对白平衡',`${first}, ${second}`),unlinked=call('一般集合',''),orphan=call('已撤下的一镜',missing);
 const data={rows:[target,another,call('已归档',second,'已归档'),unlinked,orphan]};
 const matches=term=>timelineRows(data,state,term),ids=term=>matches(term).map(hit=>hit.record.id);
 assert.deepEqual(ids('02'),[target.id,another.id]);assert.deepEqual(ids('衣料纹路'),ids('2'));assert.deepEqual(ids('局部确'),[target.id]);
 assert.deepEqual(matches('局部确认')[0].links,[{id:second,label:'02 · 衣料纹路'}]);assert.deepEqual(ids('07'),[]);
 state.order=[second,first];state.blocks[1].text='新的现场名称';
 assert.deepEqual(ids('01'),[target.id,another.id]);assert.deepEqual(ids('02'),[another.id]);assert.deepEqual(ids('衣料纹路'),[]);
 assert.deepEqual(matches('新的现场名称')[0].links,[{id:second,label:'01 · 新的现场名称'}]);
 assert.deepEqual(matches('一般集合')[0].links,[]);assert.deepEqual(matches('已撤下')[0].links,[{id:missing,label:null}]);
 assert.equal(target.cells.shots,`${second.toUpperCase()}, ${second}`);
});
