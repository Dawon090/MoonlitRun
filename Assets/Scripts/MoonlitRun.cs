using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Original arcade-style auto-scrolling space shooter. Everything is drawn at runtime.
public sealed class MoonlitRun : MonoBehaviour
{
    const float LeftEdge = -4.45f, RightEdge = 4.55f, TopEdge = 4.25f, BottomEdge = -4.15f;
    enum EnemyKind { Scout, Hunter, Bomber }
    enum PickupKind { Weapon, Repair, Nova }
    sealed class Foe { public Transform t; public SpriteRenderer r; public EnemyKind kind; public float hp, age, fireAt, phase; }
    sealed class Shot { public Transform t; public Vector2 v; public float life, damage; public bool friendly, grazed; }
    sealed class Drop { public Transform t; public PickupKind kind; public float age; }
    sealed class Backdrop { public Transform t; public float speed, resetX; }

    static Sprite shipSprite, scoutSprite, hunterSprite, bomberSprite, bossSprite, shotSprite, hostileSprite, starSprite, rockSprite, crystalSprite, ringSprite;
    readonly List<Foe> foes = new List<Foe>();
    readonly List<Shot> shots = new List<Shot>();
    readonly List<Drop> drops = new List<Drop>();
    readonly List<Backdrop> scenery = new List<Backdrop>();
    Transform ship, boss, cameraRig;
    SpriteRenderer shipRenderer, bossRenderer;
    Rigidbody2D unusedBody;
    Text scoreText, statusText, calloutText, bossTitle;
    Image bossFill, bossBack, dashFill, weaponPip1, weaponPip2;
    float elapsed, spawnTimer, fireTimer, dashCooldown, dashDuration, invincible, comboTimer, calloutTimer, bossFireTimer, bossMoveTimer, shake;
    int score, lives = 3, weaponLevel = 1, combo, bestCombo;
    float bossHp, bossMaxHp = 100f;
    bool bossActive, bossDefeated, gameOver;
    Vector3 cameraHome;
    Color cyan = new Color(.33f, .94f, .96f), gold = new Color(1f, .77f, .34f), coral = new Color(1f, .34f, .43f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { if (SceneManager.GetActiveScene().name == "MoonlitRun" && FindFirstObjectByType<MoonlitRun>() == null) new GameObject("STARWAVE - arcade flight").AddComponent<MoonlitRun>(); }

    void Start()
    {
        Application.targetFrameRate = 120;
        if (Camera.main == null) { var c = new GameObject("Main Camera").AddComponent<Camera>(); c.tag = "MainCamera"; }
        Camera.main.orthographic = true; Camera.main.orthographicSize = 5.3f; Camera.main.backgroundColor = new Color(.025f,.045f,.12f);
        cameraRig = Camera.main.transform; cameraHome = new Vector3(0,0,-10); cameraRig.position = cameraHome;
        BuildSprites(); BuildBackdrop(); BuildShip(); BuildHud();
        Announce("SECTOR 01: THE QUIET BELT", 2.4f);
    }

    Sprite Pixel(int w, int h, System.Func<int,int,Color> paint)
    {
        var tex = new Texture2D(w,h,TextureFormat.RGBA32,false); tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[w*h]; for(int y=0;y<h;y++) for(int x=0;x<w;x++) pixels[y*w+x] = paint(x,y);
        tex.SetPixels(pixels); tex.Apply(); return Sprite.Create(tex,new Rect(0,0,w,h),new Vector2(.5f,.5f),16);
    }
    Sprite Solid(Color c) => Pixel(8,8,(x,y)=>c);
    Sprite Circle(Color c, float inner = 0f)
    { return Pixel(32,32,(x,y)=> { float d=Vector2.Distance(new Vector2(x,y),new Vector2(15.5f,15.5f))/15.5f; return d<=1f && d>=inner?c:Color.clear; }); }
    void BuildSprites()
    {
        if(shipSprite != null) return;
        shipSprite = Pixel(40,28,(x,y)=> {
            float cy=13.5f, halfWidth=Mathf.Lerp(12f,1.5f,Mathf.Clamp01((x-3f)/32f));
            if(x>=3&&x<=35&&Mathf.Abs(y-cy)<=halfWidth) {
                if(x>=31) return new Color(1f,.9f,.67f);
                if(x>=20&&Mathf.Abs(y-cy)<3) return new Color(.58f,.96f,1f);
                if(x<13&&Mathf.Abs(y-cy)>4) return new Color(.98f,.42f,.38f);
                return x<8?new Color(.75f,.86f,1f):new Color(.28f,.8f,.95f);
            }
            if(x<9&&((y>=1&&y<=5)||(y>=22&&y<=26))) return new Color(.94f,.51f,.43f);
            if(x<6&&((y<=3)||(y>=24))) return new Color(1f,.75f,.37f);
            return Color.clear;
        });
        scoutSprite = Pixel(28,24,(x,y)=> { float dx=Mathf.Abs(x-13.5f),dy=Mathf.Abs(y-11.5f); if(dx+dy*.75f<10)return (x+y)%5==0?new Color(.95f,.52f,.62f):new Color(.63f,.28f,.55f); if(x<5&&dy<3)return gold;return Color.clear; });
        hunterSprite = Pixel(28,26,(x,y)=> { float dx=(x-13.5f)/12f,dy=(y-12.5f)/10f,d=dx*dx+dy*dy; if(d<1f)return d<.22f?new Color(1f,.81f,.42f):new Color(.79f,.3f,.4f); if(x>18&&Mathf.Abs(y-12)<2)return new Color(1f,.7f,.34f);return Color.clear; });
        bomberSprite = Pixel(30,28,(x,y)=> { float dx=(x-14.5f)/13,dy=(y-13.5f)/12,d=dx*dx+dy*dy; if(d<1&&d>.45f)return new Color(.61f,.42f,.9f);if(d<=.45f)return new Color(1f,.76f,.38f);if(x<5&&Mathf.Abs(y-13.5f)<2)return cyan;return Color.clear; });
        bossSprite = Pixel(64,56,(x,y)=> {float dx=(x-31.5f)/31,dy=(y-27.5f)/25,d=dx*dx+dy*dy;if(d<1&&d>.76f)return new Color(.95f,.3f,.52f);if(d<=.76f){if(d<.12f)return new Color(1f,.88f,.61f);if((x+y)%9<2)return new Color(.48f,.2f,.53f);return new Color(.57f,.29f,.69f);}if(x>48&&Mathf.Abs(y-27.5f)<3)return gold;return Color.clear;});
        shotSprite = Circle(new Color(.56f,1f,1f)); hostileSprite = Circle(new Color(1f,.38f,.55f)); starSprite = Solid(new Color(.61f,.8f,1f)); rockSprite = Circle(new Color(.3f,.39f,.63f)); crystalSprite = Pixel(20,24,(x,y)=>Mathf.Abs(x-9.5f)<Mathf.Min(y,23-y)*.63f?gold:Color.clear); ringSprite = Circle(new Color(.8f,.95f,1f),.82f);
    }
    GameObject SpriteObj(string name, Sprite sprite, Vector3 at, int order, Vector3 size)
    { var o=new GameObject(name);o.transform.position=at;o.transform.localScale=size;var sr=o.AddComponent<SpriteRenderer>();sr.sprite=sprite;sr.sortingOrder=order;return o; }
    void BuildBackdrop()
    {
        var sky=SpriteObj("Velvet nebula",Solid(new Color(.035f,.065f,.16f)),new Vector3(0,0,9),-30,new Vector3(70,30,1));
        for(int i=0;i<65;i++) {float x=Random.Range(-15f,15f),y=Random.Range(-7f,7f),s=Random.Range(.035f,.11f);var a=SpriteObj("Distant star",starSprite,new Vector3(x,y,7),-20,Vector3.one*s);scenery.Add(new Backdrop{t=a.transform,speed=Random.Range(.15f,.45f),resetX=Random.Range(13f,19f)});}
        for(int i=0;i<9;i++) {float x=-13+i*3.4f,y=Random.Range(-5f,5f),s=Random.Range(.35f,.8f);var r=SpriteObj("Drifting asteroid",rockSprite,new Vector3(x,y,6),-15,Vector3.one*s);scenery.Add(new Backdrop{t=r.transform,speed=Random.Range(.55f,.9f),resetX=Random.Range(15f,20f)});}
        var planet=SpriteObj("Distant moon",Circle(new Color(.12f,.18f,.37f)),new Vector3(5.5f,3.3f,8),-12,new Vector3(2.4f,2.4f,1));
        var halo=SpriteObj("Moon halo",ringSprite,planet.transform.position+new Vector3(0,0,-.1f),-11,new Vector3(3.8f,3.8f,1));
    }
    void BuildShip()
    {
        var o=SpriteObj("Player - Kite",shipSprite,new Vector3(-3.15f,0,0),10,Vector3.one*.85f);ship=o.transform;shipRenderer=o.GetComponent<SpriteRenderer>();
    }
    Text MakeText(Transform parent,string value,Vector2 at,Vector2 size,int font,TextAnchor align,Color color)
    {var o=new GameObject("Text");o.transform.SetParent(parent,false);var rt=o.AddComponent<RectTransform>();rt.anchorMin=rt.anchorMax=new Vector2(.5f,.5f);rt.pivot=new Vector2(.5f,.5f);rt.anchoredPosition=at;rt.sizeDelta=size;var t=o.AddComponent<Text>();t.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");t.text=value;t.fontSize=font;t.alignment=align;t.color=color;t.fontStyle=FontStyle.Bold;return t;}
    Image Panel(Transform parent,Vector2 at,Vector2 size,Color c)
    {var o=new GameObject("Light panel");o.transform.SetParent(parent,false);var r=o.AddComponent<RectTransform>();r.anchorMin=r.anchorMax=new Vector2(.5f,.5f);r.pivot=new Vector2(.5f,.5f);r.anchoredPosition=at;r.sizeDelta=size;var im=o.AddComponent<Image>();im.color=c;return im;}
    void BuildHud()
    {
        var canvas=new GameObject("STARWAVE HUD").AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=30;canvas.gameObject.AddComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;canvas.gameObject.AddComponent<GraphicRaycaster>();
        Panel(canvas.transform,new Vector2(0,200),new Vector2(1000,82),new Color(.015f,.025f,.075f,.82f));
        MakeText(canvas.transform,"STARWAVE   /   LAST FLIGHT",new Vector2(-260,218),new Vector2(260,30),18,TextAnchor.MiddleLeft,new Color(.65f,.9f,1));
        scoreText=MakeText(canvas.transform,"SCORE  000000     x1",new Vector2(-260,184),new Vector2(260,30),17,TextAnchor.MiddleLeft,new Color(1f,.88f,.65f));
        statusText=MakeText(canvas.transform,"HULL  <3>      GUN  I",new Vector2(260,200),new Vector2(260,34),17,TextAnchor.MiddleRight,new Color(.8f,.95f,1));
        calloutText=MakeText(canvas.transform,"",new Vector2(0,65),new Vector2(700,46),24,new TextAnchor(),gold);
        MakeText(canvas.transform,"WASD / ARROWS  MOVE      SPACE  FIRE      SHIFT  DASH",new Vector2(0,-205),new Vector2(720,28),15,TextAnchor.MiddleCenter,new Color(.57f,.68f,.84f));
        dashFill=Panel(canvas.transform,new Vector2(0,-178),new Vector2(130,5),cyan);
        bossTitle=MakeText(canvas.transform,"",new Vector2(0,167),new Vector2(500,26),15,TextAnchor.MiddleCenter,coral);
        bossBack=Panel(canvas.transform,new Vector2(0,145),new Vector2(440,8),new Color(.12f,.12f,.22f,.9f));
        bossFill=Panel(canvas.transform,new Vector2(-220,145),new Vector2(440,8),coral);
        bossFill.rectTransform.pivot=new Vector2(0,.5f);bossFill.rectTransform.anchorMin=bossFill.rectTransform.anchorMax=new Vector2(.5f,.5f);bossFill.rectTransform.anchoredPosition=new Vector2(-220,145);bossFill.gameObject.SetActive(false);bossBack.gameObject.SetActive(false);bossTitle.gameObject.SetActive(false);
        weaponPip1=Panel(canvas.transform,new Vector2(392,-23),new Vector2(8,8),gold);weaponPip2=Panel(canvas.transform,new Vector2(405,-23),new Vector2(8,8),gold);weaponPip1.gameObject.SetActive(false);weaponPip2.gameObject.SetActive(false);
    }
    void Announce(string text,float duration=1.4f){calloutText.text=text;calloutTimer=duration;}
    void Update()
    {
        float dt=Time.deltaTime;elapsed+=dt;
        if(gameOver){if(Keyboard.current!=null&&Keyboard.current.rKey.wasPressedThisFrame)SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);return;}
        var k=Keyboard.current;Vector2 input=Vector2.zero;
        if(k!=null) input=new Vector2((k.dKey.isPressed||k.rightArrowKey.isPressed?1:0)-(k.aKey.isPressed||k.leftArrowKey.isPressed?1:0),(k.wKey.isPressed||k.upArrowKey.isPressed?1:0)-(k.sKey.isPressed||k.downArrowKey.isPressed?1:0));
        if(input.sqrMagnitude>1)input.Normalize();
        dashCooldown=Mathf.Max(0,dashCooldown-dt);dashDuration=Mathf.Max(0,dashDuration-dt);invincible=Mathf.Max(0,invincible-dt);comboTimer=Mathf.Max(0,comboTimer-dt);calloutTimer=Mathf.Max(0,calloutTimer-dt);
        if(comboTimer<=0)combo=0;
        if(k!=null&&k.leftShiftKey.wasPressedThisFrame&&dashCooldown<=0){dashDuration=.24f;dashCooldown=2.1f;invincible=Mathf.Max(invincible,.34f);Announce("PHASE DASH",.45f);}
        float speed=dashDuration>0?15f:6.5f;ship.position+=new Vector3(input.x,input.y,0)*speed*dt;ship.position=new Vector3(Mathf.Clamp(ship.position.x,LeftEdge,2.25f),Mathf.Clamp(ship.position.y,BottomEdge,TopEdge),0);
        shipRenderer.color=invincible>0&&Mathf.Sin(Time.time*34)>0?new Color(1,1,1,.42f):Color.white;
        if(k!=null&&k.spaceKey.isPressed){fireTimer-=dt;if(fireTimer<=0){Fire();fireTimer=weaponLevel>=3?.12f:weaponLevel==2?.17f:.22f;}}else fireTimer=0;
        UpdateBackdrop(dt);UpdateFoes(dt);UpdateShots(dt);UpdateDrops(dt);UpdateBoss(dt);UpdateStatus(dt);
    }
    void Fire()
    {
        if(weaponLevel==1) PlayerShot(ship.position+Vector3.right*.72f,0);
        else if(weaponLevel==2){PlayerShot(ship.position+Vector3.right*.65f,.08f);PlayerShot(ship.position+Vector3.right*.65f,-.08f);}
        else {PlayerShot(ship.position+Vector3.right*.62f,.16f);PlayerShot(ship.position+Vector3.right*.75f,0);PlayerShot(ship.position+Vector3.right*.62f,-.16f);}
        var flash=SpriteObj("Muzzle spark",shotSprite,ship.position+Vector3.right*.77f,11,Vector3.one*.38f);Destroy(flash,.045f);
    }
    void PlayerShot(Vector3 p,float yoff)
    {var o=SpriteObj("Ion bolt",shotSprite,p+new Vector3(0,yoff,0),8,new Vector3(.34f,.18f,1));shots.Add(new Shot{t=o.transform,v=new Vector2(14f, yoff*14f),life=1.1f,damage=weaponLevel==3?1.4f:1f,friendly=true});}
    void HostileShot(Vector3 p,Vector2 direction,float speed=5.6f)
    {var o=SpriteObj("Enemy pulse",hostileSprite,p,7,new Vector3(.28f,.28f,1));Vector2 v=direction.normalized*speed;shots.Add(new Shot{t=o.transform,v=v,life=4.3f,damage=1,friendly=false});}
    void UpdateBackdrop(float dt)
    {foreach(var b in scenery){if(!b.t)continue;b.t.position+=Vector3.left*b.speed*dt;if(b.t.position.x<-13)b.t.position=new Vector3(b.resetX,Random.Range(-7f,7f),b.t.position.z);}}
    void SpawnFoe()
    {
        EnemyKind kind=(EnemyKind)Random.Range(0,3);Sprite sp=kind==EnemyKind.Scout?scoutSprite:kind==EnemyKind.Hunter?hunterSprite:bomberSprite;
        var o=SpriteObj(kind==EnemyKind.Scout?"Skitter drone":kind==EnemyKind.Hunter?"Swoop interceptor":"Pulse bomber",sp,new Vector3(9.2f,Random.Range(-3.5f,3.5f),0),9,kind==EnemyKind.Bomber?Vector3.one*.95f:Vector3.one*.85f);
        var f=new Foe{t=o.transform,r=o.GetComponent<SpriteRenderer>(),kind=kind,hp=kind==EnemyKind.Bomber?4:kind==EnemyKind.Hunter?3:2,age=Random.Range(0f,5f),fireAt=Random.Range(.6f,2f),phase=Random.Range(0f,6.28f)};foes.Add(f);
    }
    void UpdateFoes(float dt)
    {
        if(!bossDefeated){spawnTimer-=dt;if(spawnTimer<=0&&(!bossActive||foes.Count<3)){SpawnFoe();float pace=Mathf.Lerp(1.45f,.7f,Mathf.Clamp01(elapsed/45));spawnTimer=pace*Random.Range(.72f,1.25f);}}
        for(int i=foes.Count-1;i>=0;i--){var f=foes[i];if(!f.t){foes.RemoveAt(i);continue;}f.age+=dt;float dx=f.kind==EnemyKind.Bomber?3.5f:f.kind==EnemyKind.Hunter?4.1f:5.0f;
            float y=f.t.position.y;if(f.kind==EnemyKind.Hunter){y=Mathf.MoveTowards(y,ship.position.y,dt*(1.7f+Mathf.Sin(f.age*2)*.5f));f.t.position+=Vector3.left*dx*dt;}
            else {f.t.position+=Vector3.left*dx*dt;y+=Mathf.Sin(f.age*2.3f+f.phase)*dt*(f.kind==EnemyKind.Bomber?1.8f:2.5f);}
            f.t.position=new Vector3(f.t.position.x,y,0);f.r.transform.rotation=Quaternion.Euler(0,0,Mathf.Sin(f.age*3)*8);
            if(f.kind!=EnemyKind.Scout){f.fireAt-=dt;if(f.fireAt<=0&&f.t.position.x<7){HostileShot(f.t.position,((Vector2)ship.position-(Vector2)f.t.position).normalized, f.kind==EnemyKind.Bomber?4.2f:5.2f);f.fireAt=f.kind==EnemyKind.Bomber?1.65f:2.3f;}}
            if(f.t.position.x<-6){Destroy(f.t.gameObject);foes.RemoveAt(i);}
            else if(invincible<=0&&Vector2.Distance(f.t.position,ship.position)<.76f){RemoveFoe(i,true);HitPlayer();}
        }
    }
    void RemoveFoe(int index,bool collided)
    {if(index<0||index>=foes.Count)return;var f=foes[index];if(f.t)Destroy(f.t.gameObject);foes.RemoveAt(index);if(collided)return;combo=Mathf.Min(9,combo+1);bestCombo=Mathf.Max(bestCombo,combo);comboTimer=3.2f;score+=(100+combo*25)*(weaponLevel>1?1:1);if(Random.value<.19f)DropPickup(f.t?f.t.position:ship.position+Vector3.right*2);Burst(f.t?f.t.position:ship.position,cyan,8);}
    void UpdateShots(float dt)
    {
        for(int i=shots.Count-1;i>=0;i--){var s=shots[i];if(!s.t){shots.RemoveAt(i);continue;}s.life-=dt;s.t.position+=new Vector3(s.v.x,s.v.y,0)*dt;
            if(s.friendly){bool hit=false;for(int j=foes.Count-1;j>=0;j--)if(foes[j].t&&Vector2.Distance(s.t.position,foes[j].t.position)<.62f){foes[j].hp-=s.damage;Burst(s.t.position,cyan,3);if(foes[j].hp<=0)RemoveFoe(j,false);hit=true;break;}
                if(!hit&&bossActive&&boss&&Vector2.Distance(s.t.position,boss.position)<1.85f){bossHp-=s.damage;hit=true;if(bossHp<=0)DefeatBoss();}
                if(hit||s.life<=0||s.t.position.x>10)DestroyShot(i);
            }else {float near=Vector2.Distance(s.t.position,ship.position);if(invincible<=0&&near<.48f){DestroyShot(i);HitPlayer();}else {if(!s.grazed&&near<.9f){s.grazed=true;score+=75;dashCooldown=Mathf.Max(0,dashCooldown-.35f);comboTimer=3.2f;}if(s.life<=0||s.t.position.x<-6||s.t.position.y<TopEdge*-1.5f||s.t.position.y>TopEdge*1.5f)DestroyShot(i);}}
        }
    }
    void DestroyShot(int i){if(shots[i].t)Destroy(shots[i].t.gameObject);shots.RemoveAt(i);}
    void DropPickup(Vector3 at)
    {PickupKind kind=Random.value<.63f?PickupKind.Weapon:Random.value<.62f?PickupKind.Repair:PickupKind.Nova;var o=SpriteObj(kind==PickupKind.Weapon?"Weapon cell":kind==PickupKind.Repair?"Hull cell":"Nova charge",crystalSprite,at,10,new Vector3(.8f,.8f,1));o.GetComponent<SpriteRenderer>().color=kind==PickupKind.Weapon?gold:kind==PickupKind.Repair?cyan:new Color(1f,.53f,.8f);drops.Add(new Drop{t=o.transform,kind=kind});}
    void UpdateDrops(float dt)
    {for(int i=drops.Count-1;i>=0;i--){var d=drops[i];if(!d.t){drops.RemoveAt(i);continue;}d.age+=dt;d.t.position+=new Vector3(-2.4f,Mathf.Sin(d.age*3)*.8f,0)*dt;d.t.Rotate(0,0,90*dt);if(Vector2.Distance(d.t.position,ship.position)<.7f){if(d.kind==PickupKind.Weapon){weaponLevel=Mathf.Min(3,weaponLevel+1);Announce("WEAPON OVERDRIVE",1.1f);score+=250;}else if(d.kind==PickupKind.Repair){lives=Mathf.Min(5,lives+1);Announce("HULL REPAIRED",1.1f);score+=200;}else {foreach(var f in foes)if(f.t)f.hp-=8;foreach(var s in shots)if(!s.friendly&&s.t)Destroy(s.t.gameObject);Announce("NOVA BURST",1.1f);score+=300;}Destroy(d.t.gameObject);drops.RemoveAt(i);}else if(d.t.position.x<-6){Destroy(d.t.gameObject);drops.RemoveAt(i);}}}
    void HitPlayer()
    {if(invincible>0||gameOver)return;lives--;combo=0;comboTimer=0;invincible=1.25f;shake=.32f;Burst(ship.position,coral,18);for(int i=shots.Count-1;i>=0;i--)if(!shots[i].friendly)DestroyShot(i);if(lives<=0){gameOver=true;calloutText.text="FLIGHT ENDED\nR  -  FLY AGAIN";calloutText.fontSize=34;}}
    void Burst(Vector3 at,Color color,int count)
    {for(int i=0;i<count;i++){float a=Random.value*Mathf.PI*2,s=Random.Range(1.2f,5.5f),life=Random.Range(.2f,.55f);var o=SpriteObj("Spark",shotSprite,at,15,Vector3.one*Random.Range(.12f,.28f));o.GetComponent<SpriteRenderer>().color=color;StartCoroutine(Spark(o.transform,new Vector2(Mathf.Cos(a)*s,Mathf.Sin(a)*s),life));}}
    System.Collections.IEnumerator Spark(Transform t,Vector2 v,float life)
    {float left=life;while(left>0&&t){float dt=Time.deltaTime;left-=dt;t.position+=new Vector3(v.x,v.y,0)*dt;v*=.94f;t.localScale*=.96f;yield return null;}if(t)Destroy(t.gameObject);}
    void UpdateBoss(float dt)
    {
        if(!bossActive&&!bossDefeated&&elapsed>30){bossActive=true;bossHp=bossMaxHp;var o=SpriteObj("BOSS - ECLIPSE MANTA",bossSprite,new Vector3(9,0,0),12,new Vector3(2.5f,2.5f,1));boss=o.transform;bossRenderer=o.GetComponent<SpriteRenderer>();bossMoveTimer=0;bossFireTimer=.9f;Announce("WARNING: ECLIPSE MANTA",2.3f);bossTitle.gameObject.SetActive(true);bossBack.gameObject.SetActive(true);bossFill.gameObject.SetActive(true);}
        if(!bossActive||!boss)return;bossMoveTimer+=dt;float targetX=bossMoveTimer<2.2f?Mathf.Lerp(9,3.35f,Mathf.Clamp01(bossMoveTimer/2.2f)):3.35f;float targetY=Mathf.Sin(bossMoveTimer*(bossHp<bossMaxHp*.5f?1.6f:1.05f))*2.45f;boss.position=Vector3.Lerp(boss.position,new Vector3(targetX,targetY,0),1-Mathf.Exp(-3*dt));bossRenderer.color=bossHp<bossMaxHp*.5f&&Mathf.Sin(Time.time*18)>0?new Color(1,.68f,.82f):Color.white;
        bossFireTimer-=dt;if(bossFireTimer<=0){Vector2 aim=((Vector2)ship.position-(Vector2)boss.position).normalized;int n=bossHp<bossMaxHp*.5f?7:5;float spread=bossHp<bossMaxHp*.5f?.68f:.45f;for(int i=0;i<n;i++){float ang=(-spread+(2*spread*i/(n-1)));Vector2 dir=new Vector2(aim.x*Mathf.Cos(ang)-aim.y*Mathf.Sin(ang),aim.x*Mathf.Sin(ang)+aim.y*Mathf.Cos(ang));HostileShot(boss.position+Vector3.left*.7f,dir,bossHp<bossMaxHp*.5f?6.5f:5.1f);}bossFireTimer=bossHp<bossMaxHp*.5f?.72f:1.08f;}
        float pct=Mathf.Clamp01(bossHp/bossMaxHp);bossFill.rectTransform.sizeDelta=new Vector2(440*pct,8);if(calloutTimer<=0)calloutText.text="";
    }
    void DefeatBoss()
    {if(!bossActive)return;bossActive=false;bossDefeated=true;if(boss){Burst(boss.position,gold,50);Destroy(boss.gameObject);}boss=null;score+=5000+combo*100;combo=Mathf.Min(9,combo+3);bossTitle.text="SECTOR CLEARED";bossTitle.color=gold;bossFill.gameObject.SetActive(false);Announce("ECLIPSE MANTA DOWN!",4);StartCoroutine(VictoryAfter(4.2f));}
    System.Collections.IEnumerator VictoryAfter(float delay){yield return new WaitForSeconds(delay);if(gameOver)yield break;gameOver=true;calloutText.text="SECTOR CLEARED\nSCORE  "+score.ToString("000000")+"    -    R TO REPLAY";calloutText.fontSize=30;}
    void UpdateStatus(float dt)
    {if(!bossActive&&!bossDefeated&&elapsed>18&&Mathf.FloorToInt(elapsed)%12==0&&calloutTimer<=0)Announce("CONTACTS INBOUND",.8f);scoreText.text="SCORE  "+score.ToString("000000")+"     x"+Mathf.Max(1,Mathf.Min(5,1+combo/2));statusText.text="HULL  "+new string('|',Mathf.Max(0,lives))+"      GUN  "+new string('I',weaponLevel);if(calloutTimer<=0&&!bossDefeated)calloutText.text="";dashFill.rectTransform.sizeDelta=new Vector2(130*(1-Mathf.Clamp01(dashCooldown/2.1f)),5);if(shake>0){shake=Mathf.Max(0,shake-dt);cameraRig.position=cameraHome+(Vector3)(Random.insideUnitCircle*shake);}else cameraRig.position=cameraHome;}
}
