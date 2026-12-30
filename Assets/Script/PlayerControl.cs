using UnityEngine;

/// <summary>
/// 旧的连续速度移动（保留作参考）。
///
/// 新的关卡玩法是一格一格走的，主角身上应该挂 CircuitGame.StepPlayer。
/// 如果同一个物体上同时存在 StepPlayer，本脚本会自动让位，避免两个脚本
/// 抢着设置 Rigidbody2D 的速度。
/// </summary>
public class PlayerControl : MonoBehaviour
{
    private Animator animator;
    private Rigidbody2D rBody;

    // 移动方向：松手归零
    private Vector2 moveDir;
    // 朝向：松手保留，只负责动画
    private Vector2 facingDir = Vector2.down;

    void Start()
    {
        animator = GetComponent<Animator>();
        rBody = GetComponent<Rigidbody2D>();

        // 有格移动脚本时，这套连续移动就不要再插手了
        if (GetComponent<CircuitGame.StepPlayer>() != null)
        {
            enabled = false;
            return;
        }
    }

    void Update()
    {
        float horizontal = Input.GetAxisRaw("Horizontal");
        float vertical = Input.GetAxisRaw("Vertical");

        // 谁最后按下，谁生效，同时只有一个轴
        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
            moveDir = Vector2.left;
        else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
            moveDir = Vector2.right;
        else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W))
            moveDir = Vector2.up;
        else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S))
            moveDir = Vector2.down;

        // 当前方向键是否还按着
        bool stillHolding =
            (moveDir.x < 0 && horizontal < 0) ||
            (moveDir.x > 0 && horizontal > 0) ||
            (moveDir.y < 0 && vertical < 0) ||
            (moveDir.y > 0 && vertical > 0);

        // 松手：移动归零，但朝向保留
        if (!stillHolding)
            moveDir = Vector2.zero;
        else
            facingDir = moveDir;   // 只有在真正移动时才更新朝向

        // 动画：朝向用 facingDir，速度用 moveDir
        animator.SetFloat("Horizontal", facingDir.x);
        animator.SetFloat("Vertical", facingDir.y);
        animator.SetFloat("Speed", moveDir.magnitude);

        // 移动
        rBody.linearVelocity = moveDir * 0.5f;
    }
}