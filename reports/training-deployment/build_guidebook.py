
from pathlib import Path
import json,re,sys,html
from reportlab.pdfgen import canvas
from reportlab.platypus import BaseDocTemplate,PageTemplate,Frame,Paragraph,Spacer,Image,PageBreak,Table,TableStyle,KeepTogether,CondPageBreak
from reportlab.platypus.tableofcontents import TableOfContents
from reportlab.lib import colors
from reportlab.lib.styles import getSampleStyleSheet,ParagraphStyle
from reportlab.lib.enums import TA_LEFT,TA_CENTER
from reportlab.lib.pagesizes import A4
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'output/pdf/AIO-Finder-Latest-Team-Guidebook.pdf'
DATA=json.loads((ROOT/'frontend/src/content/training-guide.json').read_text(encoding='utf-8-sig'))
PIC=ROOT/'frontend/public/training-assets/screenshots'
VER=ROOT/'reports/training-deployment'
for n,p in [('UI','segoeui.ttf'),('UI-Bold','segoeuib.ttf'),('UI-Light','segoeuil.ttf')]:
 pdfmetrics.registerFont(TTFont(n,str(Path('C:/Windows/Fonts')/p)))
pdfmetrics.registerFontFamily('UI',normal='UI',bold='UI-Bold',italic='UI',boldItalic='UI-Bold')
GREEN=colors.HexColor('#285D50');INK=colors.HexColor('#203532');MUTED=colors.HexColor('#5C6F69');LINE=colors.HexColor('#D5DED7');PAPER=colors.HexColor('#F4F5F0')
PAGE_W,PAGE_H=A4
M=40
W=PAGE_W-2*M
styles=getSampleStyleSheet()
styles.add(ParagraphStyle('BookTitle',fontName='UI-Bold',fontSize=36,leading=43,textColor=INK,spaceAfter=16))
styles.add(ParagraphStyle('Part',fontName='UI-Bold',fontSize=24,leading=30,textColor=GREEN,spaceAfter=14,keepWithNext=True))
styles.add(ParagraphStyle('Module',fontName='UI-Bold',fontSize=19,leading=24,textColor=INK,spaceAfter=9,keepWithNext=True))
styles.add(ParagraphStyle('Sub',fontName='UI-Bold',fontSize=12,leading=16,textColor=INK,spaceBefore=8,spaceAfter=7,keepWithNext=True))
styles.add(ParagraphStyle('BodyUI',fontName='UI',fontSize=10,leading=14,textColor=INK,spaceAfter=8))
styles.add(ParagraphStyle('SmallUI',fontName='UI',fontSize=8.2,leading=11.5,textColor=MUTED,spaceAfter=7))
styles.add(ParagraphStyle('CaptionUI',fontName='UI',fontSize=8.2,leading=11.5,textColor=MUTED,spaceBefore=5,spaceAfter=9))
styles.add(ParagraphStyle('Kicker',fontName='UI-Bold',fontSize=8.5,leading=12,textColor=GREEN,spaceAfter=9))
styles.add(ParagraphStyle('StepUI',fontName='UI',fontSize=9.7,leading=13.5,textColor=INK,leftIndent=17,firstLineIndent=-17,spaceAfter=5))
styles.add(ParagraphStyle('TOC1',fontName='UI-Bold',fontSize=10,leading=14,textColor=GREEN,spaceBefore=8))
styles.add(ParagraphStyle('TOC2',fontName='UI',fontSize=9,leading=12,textColor=INK,leftIndent=12,firstLineIndent=0,spaceBefore=2))
def clean(s):
 return str(s).replace('\u2011','-').replace('\u2013','-').replace('\u2014','-').replace('\u2192',' > ').replace('\u2018',"'").replace('\u2019',"'").replace('\u201c','"').replace('\u201d','"').replace('\u00a0',' ')
def p(s,style='BodyUI'):
 return Paragraph(html.escape(clean(s)).replace('\n','<br/>'),styles[style])
def link(text,url):
 return Paragraph('<link href="'+html.escape(url,quote=True)+'" color="#285D50">'+html.escape(clean(text))+'</link>',styles['SmallUI'])
def box(text):
 t=Table([[p(text)]],colWidths=[W-2],hAlign='LEFT')
 t.setStyle(TableStyle([('BACKGROUND',(0,0),(-1,-1),PAPER),('BOX',(0,0),(-1,-1),0.6,LINE),('LEFTPADDING',(0,0),(-1,-1),12),('RIGHTPADDING',(0,0),(-1,-1),12),('TOPPADDING',(0,0),(-1,-1),9),('BOTTOMPADDING',(0,0),(-1,-1),3)]))
 return t
def figure(path,caption,max_h=380):
 im=Image(str(path))
 scale=min(W/im.imageWidth,max_h/im.imageHeight)
 im.drawWidth=im.imageWidth*scale;im.drawHeight=im.imageHeight*scale;im.hAlign='CENTER'
 return [im,p(caption,'CaptionUI')]
class BookDoc(BaseDocTemplate):
 def __init__(self,*a,**kw):
  super().__init__(*a,**kw)
  self.headingCounter=0;self.capturePages=[]
  self.addPageTemplates(PageTemplate(id='Book',frames=[Frame(M,43,W,PAGE_H-92,id='book',leftPadding=0,rightPadding=0,topPadding=0,bottomPadding=0)],onPage=self.on_page))
 def beforeDocument(self):
  self.headingCounter=0
 def on_page(self,c,d):
  if d.page==1:return
  c.saveState();c.setStrokeColor(LINE);c.setLineWidth(.5)
  c.line(M,PAGE_H-30,PAGE_W-M,PAGE_H-30)
  c.setFont('UI',8);c.setFillColor(MUTED)
  c.drawString(M,PAGE_H-23,'AIO Finder | Team guidebook')
  c.drawRightString(PAGE_W-M,PAGE_H-23,'14 December 2026')
  c.line(M,32,PAGE_W-M,32)
  c.drawString(M,21,'Neoriz Solutions / Emblingo Technologies')
  c.drawRightString(PAGE_W-M,21,str(d.page));c.restoreState()
 def afterFlowable(self,f):
  if isinstance(f,Paragraph):
   if f.style.name in ('Part','Module'):
    self.headingCounter+=1;key='section-'+str(self.headingCounter)+'-'+str(self.page)
    title=f.getPlainText();self.canv.bookmarkPage(key)
    level=0 if f.style.name=='Part' else 1
    self.canv.addOutlineEntry(title,key,level=level,closed=level==0)
    self.notify('TOCEntry',(level,title,self.page,key))

story=[]
def add(*items):story.extend(items)
def page():add(PageBreak())
# Cover
add(Spacer(1,22),p('AIO FINDER / TEAM LEARNING','Kicker'),p('Your practical\nsales guidebook','BookTitle'),
 p('Neoriz Solutions + Emblingo Technologies','Sub'),
 p('Latest deployed edition: 20261214-training2\nPrepared 14 December 2026','BodyUI'),
 Spacer(1,12),box('Every module, step by step. Includes 49 module-reference screenshots, two live Training guide views, 14 AI task examples and six fictional business scenarios.'),
 Spacer(1,18))
add(*figure(VER/'live-emblingo-training-desktop.png','The Training guide is available inside both company workspaces.',270))
add(Spacer(1,10),link('Open the live Training guide','https://finder.neorizsolutions.com/training'),
 p('Screen reference edition. Enlarge PDF figures to read small interface labels. Prices, audits and example business records are fictional training material.','SmallUI'))
page()
add(p('Contents','Part'))
toc=TableOfContents();toc.levelStyles=[styles['TOC1'],styles['TOC2']];add(toc)
page()
add(p('Start here','Part'),p('How your team should use this book','Sub'),
 p('Sign in to AIO Finder, choose the correct company workspace, then open Start Here > Training guide. Ordinary company users remain in their assigned company. Main administrators can use Switch company.'),
 box('The in-app guide automatically selects the examples for the current company. In this PDF, each company has its own chapter. Instructions and snapshots refer to release 20261214-training2; the 49 underlying module captures were made on release 20261214-review1.'),
 p('Use the live guide','Sub'))
for i,t in enumerate(['Choose a module from Learning sections, or search for a module or action.','Read its numbered steps and the company-specific test example.','Select Enlarge screenshot; close it with Escape or the close button.','Use Previous module and Next module to continue.','Expand the AI tool examples or test-data section when you need practice inputs.','Use Open module only when you intend to navigate to the real workspace.'],1):add(p(f'{i}. {t}','StepUI'))
add(p('What the screenshots mean','Sub'),p('The module-reference screenshots use a disposable database and synthetic business records. They do not represent current prospects, measured agency performance or approved prices. The two Training guide views show the deployed guide itself; surrounding toolbar badges are capture-time snapshots.'),
 p('Optional Gemini was disabled during the screenshot run. Workbench images show saved-facts checklist mode. CRM Assistant shows an example question, not a generated answer. No new inbox, WhatsApp or calendar account connection is required.'),
 p('All original images are embedded without downsampling. Use PDF zoom for dense interface labels. Instructions remain readable as normal text.','SmallUI'))
page()
add(p('A daily routine that gets work moving','Part'))
routine=[
('Choose your company','Confirm the workspace badge and use that company\'s approved knowledge.'),
('Choose a lead','Open Sales Desk, inspect due reminders and read the reason for each suggestion.'),
('Check the evidence','Match the service to a saved gap; ask a qualifying question when only category fit is known.'),
('Prepare a draft','Use the follow-up or proposal tools. Enter reviewed scope, price, dates and terms yourself.'),
('Review before sending','Save to Review queue, inspect the facts and approve the correct version. Send messages yourself.'),
('Record the real outcome','Propose notes, stage and the next reminder in Workbench. Review, approve, then explicitly Apply structured changes.')
]
for i,(title,body) in enumerate(routine,1):add(p(f'{i:02d}  {title}','Sub'),p(body))
add(box('Daily Leads and the sales shortlist are different: Daily Leads contains discovery-run results; Today\'s sales shortlist prioritizes existing CRM leads. A priority score is not a buying probability.'),
 p('Choose the service from the saved facts','Sub'))
services=[
('Website Development','No website is listed. Confirm with the owner before claiming a website does not exist.'),
('Website Redesign & SSL/Mobile Fix','A saved audit identifies HTTPS or mobile-layout signals, or actual notes identify a redesign need.'),
('WhatsApp Automation','Ask about bookings/enquiries in clinics, salons, restaurants or service businesses.'),
('Restaurant POS','Ask how restaurants, cafes and bakeries handle billing and orders.'),
('Custom Software','Use actual wholesale, logistics, manufacturing or multi-branch workflow notes.'),
('Mobile App','Qualify repeat booking, delivery, membership or fitness workflows.')
]
for title,body in services:add(p(title+': '+body,'SmallUI'))
page()
add(p('Review, approve, then Apply','Part'),
 p('Messages and structured CRM changes have different execution paths. Approval is a review decision, not permission for automatic sending.','BodyUI'))
for i,t in enumerate(['Save the draft. It appears Pending with a version number.','Compare its text and structured fields with the current CRM record and saved evidence.','Edit and save if needed. The new version requires review again. Reject incorrect drafts.','Approve the correct version. A message remains unsent; a structured CRM proposal remains unapplied.','For a structured change, choose Apply this approved change to CRM separately.','Reopen the lead and check the actual result. If the record or approved knowledge changed in the meantime, refresh and review the proposal first.'],1):add(p(f'{i}. {t}','StepUI'))
add(box('Ordinary manual CRM edits and direct reminder controls can update records immediately. Use the Workbench proposal flow when the change must wait for review.'),
 p('CRM stages','Sub'),p('New Lead > Contacted > Follow Up > Meeting Scheduled > Proposal Sent > Negotiation > Won / Lost'),
 p('Choose the most accurate stage','Sub'),p('Use notes describing what actually happened. A proposed call is not a scheduled meeting; an unaccepted quote is not Won. An opt-out should be recorded accurately and respected by outreach drafting.'),
 p('Knowledge approval','Sub'),p('Company knowledge starts as Draft. An administrator approves verified services, pricing, portfolio, terms or playbooks. Editing approved content withdraws approval until checked again. A reference URL is not fetched automatically.'),
 p('Applied screenshot note','Sub'),p('The current Applied view also displays a changed-record warning after the linked lead was updated by Apply. Applied status and the verified Contacted stage confirm completion. No additional Apply is needed.'))
page()
add(p('Sign-in reference','Part'),p('Use your own team credentials. The sign-in capture is from the disposable test environment and contains no production password.'))
add(*figure(PIC/'shared-login.png','Shared reference: AIO Finder sign-in screen. The guide itself requires authentication.',520))

# Company chapters with all 48 company-specific figures.
for slug,company in [('neoriz','Neoriz Solutions'),('emblingo','Emblingo Technologies')]:
 page();add(p(company,'Part'),p('Module-by-module learning path','Sub'),
 p('Read these instructions in your '+company+' workspace. The lesson screenshots below use only fictional business scenarios. Each module includes numbered steps, a practical exercise and one or more original captures.'))
 add(*figure(VER/('live-'+slug+'-training-desktop.png'),'Live Training guide view for '+company+'. Embedded business screenshots are synthetic examples.',360))
 add(link('Open '+company+' training in your active workspace','https://finder.neorizsolutions.com/training'),
 p('Remember: the main administrator chooses a company; a company user is locked to the company in their account. A shared source listing does not grant access to another company\'s CRM records.'))
 for mi,m in enumerate(DATA['modules'],1):
  page()
  add(p(company.upper()+f' / LESSON {mi:02d}','Kicker'),p(m['name'],'Module'))
  add(link('Live module: '+m['url'],m['url']))
  body=m['body'].split('**Exercise:**')[0].strip()
  add(p(body))
  for i,step in enumerate(m['steps'],1):add(p(f'{i}. {step}','StepUI'))
  add(Spacer(1,4),box('Practice example: '+m['samples'][slug]),Spacer(1,10))
  shots=[next(s for s in DATA['captures'] if s['company']==slug and s['key']==k) for k in m['keys']]
  # Keep the first figure with its caption; allow automatic page flow after text if needed.
  for si,s in enumerate(shots):
   if si:
    page();add(p(company.upper()+' / '+m['name'].upper(),'Kicker'),p(s['title'],'Sub'))
    if s['key']=='review-approved':add(box('Approval has completed, but the test lead is still unchanged. Apply is a separate action.'))
    if s['key']=='review-applied':add(box('The test lead is now Contacted after explicit Apply. The changed-record banner reflects that update; Applied status confirms completion.'))
    if s['key']=='proposal':add(box('The entered INR 12,000 and delivery estimate are fictional test inputs, not either company\'s approved pricing or promises.'))
    if s['key']=='structured-change':add(box('This form proposes structured fields for review. It does not apply them automatically.'))
    add(Spacer(1,10))
   cap=s['title']+'. '+s.get('note','')
   maxh=365 if si==0 else 535
   add(KeepTogether(figure(PIC/s['file'],cap,maxh)))
  if m['name']=='Admin Center':add(p('Live Admin Center requires an administrator. Training screenshots can be read by the team without granting live administrator privileges.','SmallUI'))

page()
add(p('AI Workbench: all 14 tools','Part'),
 p('These inputs work as practice prompts in either company. Select the relevant accessible lead and use approved company knowledge. Without optional Gemini, expect a saved-facts checklist rather than a model-generated answer. Only the transcript checklist was generated during the screenshot exercise.'))
for i,t in enumerate(DATA['tasks'],1):
 if i in (5,9,13):page()
 add(CondPageBreak(145),p(f'{i:02d}  '+t['task'],'Sub'),
 p('Example input: '+t['input']),
 box('What to check: '+t['expected']),Spacer(1,12))

page()
add(p('Practice scenarios','Part'),p('Six synthetic records, two companies','Sub'),
 p('These are manual learning scenarios, not a native bulk-import contract. Names, email addresses, websites, audit flags, notes and commercial values are fictional. CSV/JSON describe starting conditions; the bakery and cafe test leads were later explicitly moved from New to Contacted during the review test.'))
for slug,company in [('neoriz','Neoriz Solutions'),('emblingo','Emblingo Technologies')]:
 add(p(company,'Sub'))
 for r in [r for r in DATA['scenarios'] if r['company']==company]:
  add(KeepTogether([p(r['name'],'Sub'),p(r['category']+' | '+r['city']+' | Starting stage: '+r['stage'],'SmallUI'),p(r['notes']),p('Relevant service: '+r['recommendedService'],'SmallUI')]))
 add(Spacer(1,8))
page()
add(p('Guided practice: get to the next conversation','Part'))
exercises=[
('Neoriz: bakery website conversation','Select TEST Harbour Bakery in Sales Desk. Its saved listing has no website. Prepare a short website-development message; avoid invented traffic, lost orders or revenue. Save the message to Review queue. Verify that nothing was sent.'),
('Neoriz: salon follow-up','Use TEST Palm Salon. Notes say the owner requested a booking discussion on Friday; no time was agreed. Ask what time suits. Do not turn that request into Meeting Scheduled until a time is actually agreed.'),
('Emblingo: wholesale workflow','Use TEST Summit Wholesale. Its synthetic note says two branches track stock in spreadsheets. Ask about the workflow before proposing custom software scope or pricing.'),
('Emblingo: cafe proposal','Select TEST Jetty Cafe > Prepare your next step > Proposal. Enter the fictional menu/contact/enquiry-form scope and INR 12,000 only for this exercise. Generate, inspect the exact terms, save for review, and download the printable draft.'),
('Both companies: CRM review test','Propose a New-to-Contacted stage change in Workbench. Save, approve, then check that the lead has not changed yet. Explicitly Apply and inspect Contacted in CRM. Run this only in a test environment or with an actual completed conversation.'),
('Both companies: knowledge test','Create factual service material as Draft. Have an administrator approve it. Ask a company-knowledge question, then edit the entry and observe that it needs approval again. Never approve the fictional sample price as a real company price.')
]
for title,body in exercises:add(CondPageBreak(95),p(title,'Sub'),p(body))
page()
add(p('What stays manual','Part'))
for title,body in [
('Sending outreach','Copying, approving or downloading does not send email or WhatsApp messages. You send the final reviewed content yourself.'),
('Applying CRM proposals','Approval alone does not change the lead. Use a separate Apply action for approved structured proposals.'),
('Commercial commitments','Scope, price, timeline and terms must come from your reviewed entries or approved knowledge. Missing information remains unknown.'),
('Contact and business facts','Do not invent phone numbers, email addresses, traffic metrics, revenue, conversion rates or unmeasured defects.'),
('Connections and forecasting','No new inbox, calendar, WhatsApp, payment, signature or transcription connection is enabled. Audio transcription is not provided; transcript summaries use pasted text. Predictive forecasting is disabled.'),
('Shared listings and separate sales work','Saved source listings and admin infrastructure may be shared; CRM access, knowledge and review drafts remain scoped by company and user permissions.')
]:add(p(title,'Sub'),p(body))
add(p('Latest edition and validation','Sub'),p('This handbook describes the live training2 release deployed on 14 December 2026. The release passed frontend build/lint, nine frontend tests, isolated CRM acceptance, 18 isolated browser checks and seven live browser checks. Backups passed isolated restore checks; all 13 application-table fingerprints stayed unchanged. No production CRM records were seeded for training.'),
 link('Live app training','https://finder.neorizsolutions.com/training'),
 link('Practice scenarios JSON','https://finder.neorizsolutions.com/training-assets/test-data.json'),
 link('Practice scenarios CSV','https://finder.neorizsolutions.com/training-assets/test-data.csv'),
 p('For team learning: open Training guide, choose a module, read the steps, inspect its screenshot, then practise safely using the fictional examples.','SmallUI'))

OUT.parent.mkdir(parents=True,exist_ok=True)
doc=BookDoc(str(OUT),pagesize=A4,title='AIO Finder - Latest Team Guidebook',author='Neoriz Solutions and Emblingo Technologies',subject='Company-specific CRM training, screenshots and synthetic examples',pageCompression=1)
doc.multiBuild(story)
print(str(OUT))
print('Generated using 49 reference screenshots plus 2 live Training guide screenshots.')
