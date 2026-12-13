using System.Net.NetworkInformation;
using Unity.Services.Analytics;
using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using Unity.Cinemachine;
using System.Globalization;

public class EnemyChase : MonoBehaviour
{
    [Header("Player References")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform playerCamera;
    [SerializeField] private float angleThreshold = 0.75f; // angle threshold for player looking at enemy
    private Transform enemyPosition;
    private NavMeshAgent agent;

    [Header("Visuals")]
    [SerializeField] private Light chaseLight;
    [SerializeField] private Animator animator;
    private bool isJumpscaring = false;
    private float jumpscareDuration = 0.67f;

    // line of sight details
    [Header("Line of Sight")]
    [SerializeField] private float visionDistance = 10f;
    [SerializeField] private float visionAngle = 360f;
    [SerializeField] private LayerMask obstacleMask; // idk why i have this but we might need this, loadbearing layermask

    // searching state details
    [Header("Searching State")]
    [SerializeField] private float loseSightTime = 5f;   
    [SerializeField] private float searchDuration = 10f; 

    private Vector3 lastKnownPlayerPos;
    private float loseSightTimer = 0f;
    private float searchTimer = 0f;
    private bool reachedSearchPoint = false;

    // chase
    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 5f;
    [SerializeField] private float stoppingDistance = 1.5f;
    [SerializeField] private float repathInterval = 0.15f;
    [SerializeField] private float navMeshSampleRadius = 2f;
    private float nextRepathTime = 0f;
    //private bool isChaseMusicPlaying = false;

    [Header("Stalking")]
    [SerializeField] private float stalkInterval = 20f;  
    [SerializeField] private float stalkDuration = 20f;  
    [SerializeField] private float stalkSpeed = 3f;      

    private float stalkCooldownTimer;
    private float stalkTimer;


    // patrol points
    [Header("Patrol")]
    private bool isPatrolling = false;
    [SerializeField] private Transform[] patrolPoints;
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float waitTime = 0f;
    [SerializeField] private float patrolArriveTolerance = 0.5f;
    [SerializeField] private float patrolStuckTimeout = 1.5f;
    private float patrolStoppingDistance;

    private int currentPatrolIndex = 0;
    private float waitTimer = 0f;
    private bool waitingAtPoint = false;
    private float stuckTimer = 0f;

    // stun
    // idk we can tweak this
    [Header("Stun (durations)")]
    [SerializeField] private float minStunDuration = 0f;
    [SerializeField] private float maxStunDuration = 5f;
    [SerializeField] private float maxStunDistance = 10f;

    // cinemachine shake source
    [Header("Camera Shake")]
    [SerializeField] private float shakeInterval = 0.5f; // seconds
    private float lastShakeTime = 0f; // track last shake time
    
    private CinemachineImpulseSource impulseSource;
    // PUT THIS WHEREVER YOU CALL THE SOUND: CameraShakeManager.Instance.CameraShake(impulseSource, 1f);

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        // get enemy position
        enemyPosition = GetComponent<Transform>();

        impulseSource = GetComponent<CinemachineImpulseSource>();
        if (chaseLight != null) chaseLight.enabled = false;
        stalkCooldownTimer = stalkInterval;
    }

    //ENEMY STATES
    public enum EnemyStates
    {
        Idle,
        Chasing,
        Searching,
        Inactive,
        Stalking
    }

    private EnemyStates state = EnemyStates.Idle; // DEFAULT ENEMY STATE

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        patrolStoppingDistance = agent.stoppingDistance;
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    private bool CanSeePlayer()
    {
        if (player == null) return false;

        Vector3 origin = transform.position + Vector3.up;
        Vector3 target = player.position + Vector3.up;

        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        // check distance and angle
        if (distance > visionDistance) return false;

        float angle = Vector3.Angle(transform.forward, direction);
        if (angle > visionAngle / 2f) return false;

        // check for obstacles
        if (Physics.Raycast(origin, direction.normalized, distance, obstacleMask)) return false;
        
        return true; // else return true -> saw player
    }

    // Update is called once per frame
    void Update()
    {
        //if (CanSeePlayer())
        //{
        //    Debug.Log("spotted the player, now chasing");
        //}
        if (isJumpscaring) return;
        if (!agent.isOnNavMesh) return;

        switch (state)
        {
            case EnemyStates.Idle:
                if (chaseLight != null) chaseLight.enabled = false;
                if (CanSeePlayer())
                {
                    StartChase();
                }
                else
                {
                    stalkCooldownTimer -= Time.deltaTime;
                    if(stalkCooldownTimer <= 0f)
                    {
                        StartStalk();
                    }
                    else
                    {
                        Patrol();
                    }
                    
                }
                break;

            case EnemyStates.Chasing:
                Chase();
                break;

            case EnemyStates.Inactive:
                // no need to write anything here -> gotta check player side
                if (chaseLight != null) chaseLight.enabled = false;
                break;
            
            case EnemyStates.Searching:
                Search();
                break;
            
            case EnemyStates.Stalking:
                Stalk();
                break;
        }
    }

    // Yoinks the nearest NavMesh point around the target instead of setting directly to the player's position.
    private bool TrySetNavMeshDestination(Vector3 targetPosition)
    {
        if (NavMesh.SamplePosition(targetPosition, out NavMeshHit hit, navMeshSampleRadius, NavMesh.AllAreas))
        {
            return agent.SetDestination(hit.position);
        }

        return false;
    }

    // PATROLLING THE MAZE - IDLE
    private void Patrol()
    {
        animator.SetBool("isSearching", false); 
        animator.SetBool("playerSpotted", false);

        if (patrolPoints == null || patrolPoints.Length == 0) return;

        //AudioManager.Instance.PlayMusic(AudioManager.Instance.backgroundMusic); // force ambiance music

        agent.speed = patrolSpeed;

        // waiting at patrol point
        if (waitingAtPoint)
        {
            waitTimer += Time.deltaTime;
            if (waitTimer >= waitTime)
            {
                //Debug.Log("finished waiting at point" + currentPatrolIndex);
                waitTimer = 0f;
                waitingAtPoint = false;
                currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
                isPatrolling = false;
            }
            return;
        }

        // start moving to patrol point
        if (!isPatrolling)
        {
            Transform targetPoint = patrolPoints[currentPatrolIndex];
            if (targetPoint == null || !TrySetNavMeshDestination(targetPoint.position))
            {
                currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
                return;
            }

            isPatrolling = true;
            stuckTimer = 0f;
            //Debug.Log("moving towards " + currentPatrolIndex);
        }

        // check if dest has been reached
        if (isPatrolling && !agent.pathPending)
        {
            if (agent.pathStatus == NavMeshPathStatus.PathInvalid)
            {
                agent.ResetPath();
                currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
                isPatrolling = false;
                stuckTimer = 0f;
                return;
            }

            float arriveThreshold = Mathf.Max(agent.stoppingDistance, patrolArriveTolerance);
            if (!agent.hasPath || agent.remainingDistance <= arriveThreshold)
            {
                stuckTimer = 0f;
                isPatrolling = false;

                if (waitTime > 0f)
                {
                    agent.ResetPath();
                    waitingAtPoint = true;
                    waitTimer = 0f;
                }
                else
                {
                    currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
                }
                return;
            }

            if (agent.velocity.sqrMagnitude < 0.05f)
            {
                stuckTimer += Time.deltaTime;
                if (stuckTimer >= patrolStuckTimeout)
                {
                    agent.ResetPath();
                    currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
                    isPatrolling = false;
                    stuckTimer = 0f;
                }
            }
            else
            {
                stuckTimer = 0f;
            }
        }
    }

    // CHASING
    private void StartChase()
    {
        // stop patrolling behaviour and start dashing towards player :sob:
        state = EnemyStates.Chasing;
        animator.SetBool("playerSpotted", true); // chase animation

        if (chaseLight != null) chaseLight.enabled = true;
        
        isPatrolling = false;
        waitingAtPoint = false;
        waitTimer = 0f;
        stuckTimer = 0f;

        stalkCooldownTimer = stalkInterval;

        loseSightTimer = 0f;
        

        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.stoppingDistance = stoppingDistance;

        AudioManager.Instance.PlayRandomScreams(); // monster screeches when sees player
        AudioManager.Instance.PlayMusic(AudioManager.Instance.chaseMusic); // chase music

        // set dest to player
        nextRepathTime = Time.time + repathInterval;
        TrySetNavMeshDestination(player.position);
        Debug.Log("started chasing player");
    }

    private void Chase()
    {
        if (player == null) return;

        if (Time.time >= nextRepathTime || (!agent.hasPath && !agent.pathPending))
        {
            nextRepathTime = Time.time + repathInterval;
            TrySetNavMeshDestination(player.position);
        }
        
        // shake camera on an interval

        if (Time.time - lastShakeTime >= shakeInterval)
        {
            CameraShakeManager.Instance.CameraShake(impulseSource, 1f);
            lastShakeTime = Time.time;
        }

        // Technically still cheats to find the player for the loseSight timer, but after the timer expires it'll go to searching legitimately.
        if (CanSeePlayer())
        {
            loseSightTimer = 0f;
        }
        else
        {
            loseSightTimer += Time.deltaTime;
            if (loseSightTimer >= loseSightTime)
            {
                lastKnownPlayerPos = player.position;
                StartSearch(lastKnownPlayerPos, false);
                return;
            }
        }

        //if (!isChaseMusicPlaying)
        //{
        //    AudioManager.Instance.PlayMusic(AudioManager.Instance.chaseMusic);
        //    isChaseMusicPlaying = true;
        //}

        //AudioManager.Instance.PlayMusic(AudioManager.Instance.chaseMusic); // chase music on a longer timer

    }

    // SEARCHING
    private void StartSearch(Vector3 targetPos, bool lookInPlace)
    {
        state = EnemyStates.Searching;
        if (chaseLight != null) chaseLight.enabled = false;
        animator.SetBool("playerSpotted", false);
        AudioManager.Instance.PlayMusic(AudioManager.Instance.backgroundMusic, 1f);

        agent.isStopped = false;
        agent.stoppingDistance = patrolStoppingDistance;
        searchTimer = searchDuration;
        stuckTimer = 0f;

        if (lookInPlace)
        {
            reachedSearchPoint = true;
            agent.ResetPath();
            animator.SetBool("isSearching", true);
        }
        else
        {
            reachedSearchPoint = false;
            animator.SetBool("isSearching", false);
            TrySetNavMeshDestination(targetPos);
        }
    }

    private void Search()
    {
        // Chase again if mcgill spotted
        if (CanSeePlayer())
        {
            animator.SetBool("isSearching", false);
            StartChase();
            return;
        }

        // Go to the last known position
        if (!reachedSearchPoint)
        {
            if (!agent.pathPending)
            {
                float arriveThreshold = Mathf.Max(agent.stoppingDistance, patrolArriveTolerance);
                if (!agent.hasPath || agent.remainingDistance <= arriveThreshold || agent.pathStatus == NavMeshPathStatus.PathInvalid)
                {
                    reachedSearchPoint = true;
                    agent.ResetPath();
                    animator.SetBool("isSearching", true);
                }
            }
            return;
        }

        // Look around for searchDuration after go back to Patrol mode
        searchTimer -= Time.deltaTime;
        if (searchTimer <= 0f)
        {
            animator.SetBool("isSearching", false);
            isPatrolling = false;
            waitingAtPoint = false;
            stalkCooldownTimer = stalkInterval;
            state = EnemyStates.Idle;
        }
    }

    // STALKING
    private void StartStalk()
    {
        state = EnemyStates.Stalking;
        if (chaseLight != null) chaseLight.enabled = false;
        animator.SetBool("isSearching", false);
        animator.SetBool("playerSpotted", false);

        isPatrolling = false;
        waitingAtPoint = false;
        stuckTimer = 0f;
        stalkTimer = stalkDuration;

        agent.isStopped = false;
        agent.speed = stalkSpeed;
        agent.stoppingDistance = patrolStoppingDistance;

        TrySetNavMeshDestination(player.position);
    }

    private void Stalk()
    {
        // Chase
        if (CanSeePlayer())
        {
            StartChase();
            return;
        }

        stalkTimer -= Time.deltaTime;

        if (!agent.pathPending)
        {
            float arriveThreshold = Mathf.Max(agent.stoppingDistance, patrolArriveTolerance);
            bool reached = !agent.hasPath || agent.remainingDistance <= arriveThreshold || agent.pathStatus == NavMeshPathStatus.PathInvalid;

            if (reached)
            {
                // Search at destination
                stalkCooldownTimer = stalkInterval;
                StartSearch(transform.position, true);
                return;
            }
        }

        if (stalkTimer <= 0f)
        {
            // Go back to patrolling
            stalkCooldownTimer = stalkInterval;
            isPatrolling = false;
            state = EnemyStates.Idle;
        }
    }

    // STUN

    public void Stun()
    {

        if (state == EnemyStates.Inactive) return; // ignore if enemy alr stunned
        if (player == null) return;
        // ignore if player not looking at enemy
        Vector3 directionToEnemy = (enemyPosition.position - playerCamera.position).normalized;
        float dotProduct = Vector3.Dot(playerCamera.forward, directionToEnemy);

        if (dotProduct < angleThreshold)
        {
            Debug.Log("player not looking at enemy, stun ignored");
            return;
        }
        

        float distance = Vector3.Distance(transform.position, player.position);
        float t = Mathf.Clamp01(distance / maxStunDistance); // normalized dist -> interpolation factor
        
        // find duration of stun
        // if enemy closer -> stun duration longer
        // LINEAR INTERPOLATION..............
        float duration = Mathf.Lerp(maxStunDuration, minStunDuration, t); 
        if (duration <= 0f)
        {
            Debug.Log("enemy too far away, stun ignored");
            return;
        }

        StartCoroutine(StunCoroutine(duration));
    }

    /*
     * 1. stop enemy immediately
     * 2. wait for stun to expire
     * 3. recover
     * 4. potentially reset patrol state
     */
    private IEnumerator StunCoroutine(float duration)
    {
        animator.SetBool("isSearching", false);
        animator.SetBool("playerSpotted", false);

        state = EnemyStates.Inactive; // stun state
        AudioManager.Instance.PlayMusic(AudioManager.Instance.backgroundMusic);

        // stop enemy
        agent.isStopped = true;
        agent.ResetPath();
        Debug.Log("enemy stunned for " + duration);

        // wait for stun to be over
        yield return new WaitForSeconds(duration);

        // recover
        agent.isStopped = false;
        agent.stoppingDistance = patrolStoppingDistance;

        // reset
        isPatrolling = false;
        waitingAtPoint = false;
        waitTimer = 0f;
        stuckTimer = 0f;
        StartSearch(transform.position, true);
        //Debug.Log("enemy recovered and returning to patrol");
    }

    // lose condition player dies

    private void OnTriggerEnter(Collider other)
    {
        //Debug.Log("enemy collided with something");

        if (state == EnemyStates.Inactive) return;

        if (other.CompareTag("Player"))
        {
            //agent.isStopped = true; // stop enemy movement
            StartCoroutine(JumpscareCoroutine(player));
            //animator.SetBool("playerJumpscare", true);

            //Debug.Log("caught player");

            //SnapToEnemy(enemyPosition);

            //animator.SetBool("playerJumpscare", true);
            //GameManager.Instance.LoseGame();

        }
    }

    private IEnumerator JumpscareCoroutine(Transform player)
    {
        isJumpscaring = true;

        agent.isStopped = true;
        agent.ResetPath();

        SnapToEnemy(player);

        animator.SetBool("playerJumpscare", true);

        //agent.isStopped = true;
        //state = EnemyStates.Inactive;
        //animator.SetTrigger("jumpscare");
        yield return new WaitForSeconds(jumpscareDuration);
        GameManager.Instance.LoseGame(); // load lose scene
    }

    // make player face snap to enemy
    private void SnapToEnemy(Transform playerTransform)
    {
        Vector3 direction = transform.position - playerTransform.position;
        direction.y = 0f; // since on xz plane
        if (direction != Vector3.zero)
        {
            playerTransform.rotation = Quaternion.LookRotation(direction);
        }
        Debug.Log("player looks at enemy");
    }

}
