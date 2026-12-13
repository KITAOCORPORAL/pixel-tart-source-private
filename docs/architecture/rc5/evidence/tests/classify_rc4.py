"""Classify existing RC4 non-pass rows without treating passing reruns as replacements."""
import collections
import csv
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[5]
SOURCE = ROOT / 'docs/architecture/20261213/evidence/tests/rc4'
OUT = Path(__file__).resolve().parent

def read(path):
    with path.open(encoding='utf-8-sig', newline='') as stream:
        return list(csv.DictReader(stream, delimiter='\t'))

def key(row):
    return tuple(row[name] for name in ('project', 'class', 'method', 'row_name'))

def main():
    failures = read(SOURCE / 'final01/candidate-failures.tsv')
    supplements = read(SOURCE / 'final01/supplements.tsv')
    locations = read(SOURCE / 'locations.tsv')
    refs = {key(row): row for row in read(SOURCE / 'final01/vs-baseline.tsv')}
    rc3 = {key(row): row for row in read(SOURCE / 'final01/vs-rc3.tsv')}
    output = []
    for row in failures:
        loc = next((x for x in locations if x['class'] == row['class'].split('.')[-1]
                    and x['method'] == row['method'] and x['row_name'] == row['row_name']), {})
        cat = row['category']
        status = 'UNVERIFIED'
        category, explanation = 'A', '行为或源码合同失败；尚不能从异常类型判定产品根因，保留失败并独立定位。'
        if row['outcome'] == 'NotExecuted':
            category, explanation = 'E/F', '原门禁/运行条件未满足；保持跳过，不计通过。'
        elif cat == 'missing-explicit-isolated-root':
            category, explanation = 'E', '未提供测试明确要求的隔离输出目录；独立补验不能覆盖全量失败。'
        elif cat == 'wpf-application-process-isolation':
            category, explanation = 'C', '同一 AppDomain 重建 Application 违反 WPF 生命周期；完整 App 阶段必须新进程。'
        elif cat == 'reparse-link-creation-privilege':
            category, explanation = 'E', 'Windows 重解析点创建权限不足；不更改系统防护。'
        elif cat in ('missing-authorized-input-manifest', 'missing-dpi-evidence-artifact'):
            category, explanation = 'F', '缺授权样本、硬件配置或真实 DPI 产物；不伪造清单及验收结果。'
        elif row['class'].endswith('R53InteractionTests'):
            category, explanation = 'H', '全量首帧超过固定1000ms；Core方法级并行，RC4独立原标准三轮通过，尚不能归为产品性能修复。'
        elif 'BookingCalendarSafety' in row['class']:
            category, explanation, status = 'B', '旧测试调用空 Window_Closing，实际入口已为 OnClosing/CoordinateCloseAsync；RC5保留安全断言改为真实窗口关闭。', 'PASS-special'
        elif row['class'].endswith('RuntimeCorrectionWpfTests') and row['method']=='ClosingOwnerWithSavedCanvasDefersCloseAndCoalescesRequests':
            category, explanation, status = 'B', '旧测试反射绑定已删除 CanvasOwnerClosing；RC5通过真实 MainWindow/已保存画布/PendingClose 验证关闭退栈与请求合并，专项1/1通过。', 'PASS-special'
        elif row['class'].endswith(('PhysicalPointerDiagnosticContractTests','ModularHarnessEmbeddedEvidenceContractTests')):
            category, explanation, status = 'B', '原精确标题仍匹配旧品牌像素蛋挞，当前产品使用光镜；仅更新品牌词，保留诊断后缀/门禁/所有其他断言，相关两类16/16通过。', 'PASS-special'
        elif cat == 'source-contract-assertion':
            category, explanation = 'B/G', '固定源码/布局合同与现实现不符；需按设计及运行行为判定，不自动放宽断言。'
        elif row['class'].endswith(('R3CommandLineReviewTests', 'R54ClosureUiTests', 'EveningFeedbackWpfTests', 'AssetLibraryButtonReadabilityContractTests')):
            category, explanation = 'G', '控件入口、布局或数量断言不符；需对照当前设计和真实树验证。'
        if row['class'].endswith('UXSimplificationRegressionTests') and row['method']=='ProjectStatesAndViewerUseProductLanguage':
            category, explanation = 'B/G', 'ObjectDisposedException出现在被检查的源码字符串中；实际异常为StringAssert，不是运行时资源释放故障。'
        extra = [x for x in supplements if key(x)==key(row) and (x['run'].startswith('extra-rc4/') or x['run'].startswith('mask-recheck'))]
        output.append({**row, 'baseline':refs.get(key(row),{}).get('reference','Absent'),
            'rc3':rc3.get(key(row),{}).get('reference','Absent'), 'analysis_group':category,
            'analysis_status':status, 'path':loc.get('path',''), 'line':loc.get('line',''),
            'evidence':explanation, 'rc4_independent': ' | '.join(x['run']+':'+x['outcome'] for x in extra)})
    assert len(output)==257 and sum(x['outcome']=='Failed' for x in output)==166
    with (OUT/'rc4-classification.tsv').open('w',encoding='utf-8',newline='') as stream:
        writer=csv.DictWriter(stream,fieldnames=list(output[0]),delimiter='\t',quoting=csv.QUOTE_ALL,lineterminator='\n');writer.writeheader();writer.writerows(output)
    summary={'rc4_failed':166,'rc4_skipped':91,'failed_groups':dict(collections.Counter(x['analysis_group'] for x in output if x['outcome']=='Failed')),
             'source_sha256':{str(p.relative_to(ROOT)).replace('\\','/'):hashlib.sha256(p.read_bytes()).hexdigest() for p in (SOURCE/'final01').glob('*.tsv')},
             'limitations':['A is a triage queue, not proof of a product defect.','Groups B/G remain provisional unless independently demonstrated.','Full-run FAIL and supplementary PASS remain separate.','D has no independently proved RC4 root cause; no file lock inferred from unrelated exception text.']}
    (OUT/'rc4-classification-summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(summary,ensure_ascii=False))

if __name__=='__main__':main()
